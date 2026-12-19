// EvansCopyTrader v0.4.8 (2026-12-03) — replication, chase, reconciliation, flatten
// v0.5.0 (2026-12-15): the $500 exit ("Descale", CopyRisk.cs) is an engine order: never copied; a follower follows the
//         leader's drop through reconciliation. A liquidated follower still sits out with the rules off.
// v0.4.19 (2026-12-15): the breakeven exit ("BreakEven", CopyRisk.cs rule 14) is an engine order: never copied, and a
//         follower's own one is not undone as a hand order, and it is cancelled with the exit copies before the follower is
//         closed because the leader went flat (RunFlatChecks).
// v0.4.8: MES IS MES (user, 2026-12-03: "when i'm actually trading in the MES then you follow in the MES ... MES is MES
//         don't put any accounts in the ES. ES is ES, with the exception that if the account doesn't have the room for
//         es it trades in the MES"). A leader's micro stands for full size only while it was SENT in place of full size
//         (MicroMarket, a converted order, a swap: MarkMicroAsFull), never because the leader is micros only. That is
//         decided when the trade starts and kept until the leader has been out of the micro for a few seconds
//         (MicroAsFullTick). 2026-12-03 08:02: the leader's own MES trade became "ES" when a room dip made it micros only
//         mid-trade, and the drift fixer put two Tradeify followers into ES.
// v0.3.0: risk rules (CopyRisk.cs). Every order event goes past RiskOrderEvent first: the HardStop and Trim orders are
//         the engine's own (never copied, never undone as hand orders on a follower), and an order the rules refuse is
//         never copied. Position events give each new position its hard stop at once. A follower's entry copies and
//         reconciliation fixes are cut to its own size limit; a trade it already holds keeps its size. Buy / Sell Mkt
//         sent to the micro (MicroMarket) is judged by the rules first.
// v0.2.14: CancelOrdersKeepProtection (the CANCEL ORDERS button): every account's resting orders are cancelled except
//         those protecting an open trade in the same instrument (long keeps its sells, short its buys). Conversions of the
//         cancelled orders are dropped (no MES comes back) and the accounts are suppressed 5 s (no copy, no re-copy).
// v0.2.9: the buffer is a stop (CopyEngine.GoMicro closes the account; SwitchToMicro is gone). A follower stopped there
//         sits out (FollowerReady false: no copies, no fixes) until the leader is flat, then joins the next trade in MES.
// v0.2.8: micros only CONVERTS instead of blocking (user: "what happens on the ES should happen exactly like it does in
//         ES, except in MES", for a leader too). Every copy set carries its PRODUCT (the full-size contract the trade
//         is in); each account gets it in its own size: a micros-only follower gets the micro of the leader's order at
//         the same price and count, and a micros-only leader's MES stands for ES, so the healthy followers keep
//         trading ES. On a micros-only leader or watched account: a resting ES order is cancelled and re-sent as MES
//         (same price, count, OCO); a filled ES position is swapped (close ES, open MES, both at market, "Swap", never
//         copied); MicroMarket / MicroClose let the chart send Buy Mkt / Sell Mkt / Close straight to MES. At the
//         buffer the open trade and working orders move to MES instead of being closed. Reconciliation and the
//         leader-flat check compare positions product by product. Swap / conversion orders are never copied.
// v0.2.7: micros only (CopyEngine.cs has the rule). On a micros-only account a full-size limit / stop order is
//         cancelled the moment the broker accepts it (order event, then every tick as a backstop), and a full-size
//         position (a market order fills before any cancel could land) is closed at market at once. A micros-only
//         follower is not copied to or fixed for now (copying the micro of the leader's order is the next phase);
//         a micros-only leader's full-size orders are not copied.
// v0.2.6: hedging scope per firm. The direction lock still refuses a copy that leaves two accounts (any firm) on
//         opposite sides of one product (ES with MES); a firm whose rule covers the whole product group (Tradeify:
//         ES, NQ, YM, RTY... one group, VIX the other way) also refuses an opposite position in a related product
//         on any of its accounts, the target included. HedgeScan warns (card, nothing closed) when a firm's accounts
//         hold such positions for HedgeWarnSeconds, hand trades on watched accounts included.
// v0.2.4: a "liquidation only" rejection locks the account at once (any reason locks after FixRetries in a
//         row); a copy cancelled outside the engine drops only that follower from the set, never the leader.
// v0.2.2: leader order events are ignored while the leader's connection is down or settling (NinjaTrader's
//         reconnect re-sync replayed a filled round trip as new market orders to every follower).
//
// Phases 3 and 4 of the spec (AI Project\EvansCopyTrader\SPEC.md §4, §5, §10, §10a). This file is
// the half of the engine that talks to the broker. CopyEngine.cs keeps the roster, the rules and
// the cards. Both are one static class (partial), so everything shares the same lock and state.
//
// How it works, in one breath: the leader's order events are copied to every eligible follower
// the moment they arrive (entries at once, exits capped to the follower's position, moves and
// cancels followed, one chase to market when the leader fills and a copy has not). Every few
// seconds, and on Sync now, reconciliation compares each follower to the leader and fixes any
// difference it finds (position first, then working orders), unless the difference is still in
// flight. Nothing here trusts memory: truth is always what the account reports now, and copies
// are named "Copy <leader order id>" so they can be re-linked after any restart.
//
// Shadow mode (default on) keeps every order path dry: the code runs, logs "SHADOW would ...",
// and sends nothing. Test mode makes the roster Sim accounts only, so the whole thing can be
// exercised on Sim101 / Sim201 / Sim301 with the Simulated Data Feed before a real account is
// ever touched. Every order the engine sends is OrderEntry.Manual.

#region Using declarations
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NinjaTrader.Cbi;
#endregion

namespace NinjaTrader.NinjaScript.AddOns
{
	public static partial class CopyEngine
	{
		// ---- settings (spec 14), persisted in settings.txt ----
		public static bool ShadowMode = true;				// no orders of any kind while true
		public static bool TestMode = false;				// roster = Sim accounts only (Simulated Data Feed testing)
		public static double ChaseSeconds = 3;				// after the first fill in a set, unfilled copies go to market
		public static double ReconcileSeconds = 3;
		public static double TransitionSeconds = 5;			// a difference younger than this is "in flight", not drift
		private static readonly Dictionary<string, int> followedSide = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);	// v0.4.17 follower|instrument: side it held in the leader's current trade
		public static double FixRetrySeconds = 5;
		public static int FixRetries = 3;
		public static double ConnectStableSeconds = 10;		// nothing is sent to an account this soon after it connects
		public static double UnprotectedSeconds = 10;		// position with no stop while the leader has one -> critical card
		public static double FlatDelaySeconds = 2;			// leader flat -> followers closed after this

		public static bool IsPaused { get { return paused; } }		// v0.4.1: read without the engine lock (the window asks every second)
		private static volatile bool paused;
		private static bool forceReconcile;
		private static DateTime lastReconcile = DateTime.MinValue;
		private static DateTime leaderLastEvent = DateTime.MinValue;
		private static readonly DateTime engineStart = DateTime.Now;
		private static readonly Dictionary<string, DateTime> microAsFullBusy = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);	// v0.4.8 acct|micro: last time it held the micro or had an order in it
		private static bool microAsFullDirty;		// v0.4.8: saved on the next tick (never a file write on the order path)
		private sealed class ConvertedSend { public string Account, Micro; public Order Order; public OrderAction Action; public OrderType Type; public double Limit, Stop; public int Qty; public DateTime Since; }
		private static readonly List<ConvertedSend> convertedSends = new List<ConvertedSend>();	// v0.4.8: micro orders SubmitConverted sent in place of full size (30 s)
		public static double MicroAsFullGraceSeconds = 5;		// v0.4.8: out of the micro this long (longer than FlatDelaySeconds) = that trade is over

		private const string CopyTag = "Copy ", FixTag = "Fix", ChaseTag = "Chase", FlatTag = "Flat";
		private const string SwapTag = "Swap";		// v0.2.8: full size swapped for the micro on a micros-only account; never copied
		private const string MicroTag = "Micro";	// v0.2.8: Buy Mkt / Sell Mkt sent to the micro from the full-size chart; a leader's IS copied

		// ---- linked sets: one leader order and its copies ----
		private sealed class CopySet
		{
			public string LeaderAccount = "", LeaderOrderId = "";
			public Order Leader;
			public bool Exit;
			public double Limit, Stop;
			public int Qty;
			public readonly List<Order> Copies = new List<Order>();
			public readonly DateTime Created = DateTime.Now;
			public DateTime FirstFill = DateTime.MinValue;
			public bool Chasing;
			public readonly HashSet<string> Dropped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);	// followers whose copy was cancelled outside the engine: not re-copied
			// v0.2.8: the contract the trade is in (ES even when a micros-only leader holds MES); each follower gets it in its own size
			public Instrument Product;
			// v0.2.8: a micros-only leader's order converted to the micro keeps its set (and the copies' names)
			public string NameId;					// the id the copies are named after, once the leader order is replaced
			public Order PendingLeader;				// the converted micro order, until NinjaTrader gives it an id
			public DateTime PendingSince = DateTime.MinValue;
			public string Name { get { return CopyTag + (NameId ?? LeaderOrderId); } }
		}

		// v0.2.8: a full-size order on a micros-only leader / watched account being cancelled so it can be re-sent as the micro
		private sealed class Conversion
		{
			public string Account, From;
			public Instrument Micro;
			public OrderAction Action;
			public OrderType Type;
			public double Limit, Stop;
			public string Oco = "", Name = "";
			public TimeInForce Tif;
			public DateTime Gtd;
			public CopySet Set;						// the leader's copy set, kept alive across the conversion
			public DateTime Since = DateTime.Now;
		}
		private static readonly Dictionary<string, Conversion> conversions = new Dictionary<string, Conversion>(StringComparer.OrdinalIgnoreCase);	// acct|id of the full-size order

		private sealed class PendingExit { public string Account; public CopySet Set; }
		private sealed class FlatCheck { public DateTime Due; public Instrument Instrument; }

		private static readonly List<CopySet> sets = new List<CopySet>();
		private static readonly List<PendingExit> pendingExits = new List<PendingExit>();
		private static readonly List<FlatCheck> flatChecks = new List<FlatCheck>();
		private static readonly HashSet<string> pendingChange = new HashSet<string>();		// acct|id we just changed; the echo is not a user move
		private static readonly HashSet<string> ourCancels = new HashSet<string>();			// acct|id we cancelled; not a hand cancel
		private static readonly Dictionary<string, DateTime> chaseWaiting = new Dictionary<string, DateTime>();
		private static readonly HashSet<string> handCancelled = new HashSet<string>();		// follower hand orders already cancelled once
		private static readonly HashSet<string> microCancelled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);	// v0.2.7: full-size orders cancelled on micros-only accounts (acct|id)
		private static readonly Dictionary<string, DateTime> shadowSaid = new Dictionary<string, DateTime>();
		private static readonly List<Account> hooked = new List<Account>();

		private static readonly Dictionary<string, string> MicroMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
		{
			{ "MES", "ES" }, { "MNQ", "NQ" }, { "MYM", "YM" }, { "M2K", "RTY" }, { "MCL", "CL" }, { "MGC", "GC" }, { "MBT", "BTC" }, { "MET", "ETH" },
			{ "MNG", "NG" }, { "SIL", "SI" }, { "MHG", "HG" }, { "M6E", "6E" }, { "M6A", "6A" }, { "M6B", "6B" }, { "MJY", "6J" }, { "MCD", "6C" },
			{ "10Y", "ZN" }, { "2YY", "ZT" }, { "30Y", "ZB" }, { "5YY", "ZF" }
		};

		// ================================================================ public controls (window buttons)
		public static void Pause()
		{
			lock (sync)
			{
				if (paused) return;
				paused = true;
				Log("copying PAUSED by the trader: nothing is copied or fixed until Resume");
				RaiseCard(CardSeverity.Warning, "", "Copying paused", "Followers are left exactly as they are. Rules still run. Press Resume to continue.", false, "paused");
			}
		}

		public static void Resume()
		{
			lock (sync)
			{
				if (!paused) return;
				paused = false;
				forceReconcile = true;
				ClearCard("paused");
				Log("copying RESUMED by the trader; reconciling now");
			}
		}

		/// <summary>Sync now: the next pass reconciles every follower at once, ignoring the retry timers.</summary>
		public static void SyncNow()
		{
			lock (sync) { forceReconcile = true; Log("sync requested by the trader"); }
		}

		/// <summary>Flatten all: cancel every working order and close every position on every roster account, the leader included.</summary>
		public static void FlattenAll(string reason) { FlattenAll(reason, true); }

		/// <summary>withCard = false for the self test's resets between scenarios, so the cards stay about the scenarios.</summary>
		public static void FlattenAll(string reason, bool withCard)
		{
			lock (sync)
			{
				Log("FLATTEN ALL (" + reason + ")" + (ShadowMode ? " SHADOW: nothing sent" : ""));
				foreach (AccountInfo ai in infos.Values.Where(a => a.Connected && !a.Excluded).ToList())
					FlattenAccount(ai, reason);
				sets.Clear(); pendingExits.Clear(); flatChecks.Clear();
				if (withCard) RaiseCard(CardSeverity.Warning, "", "Flatten all", "Every account was told to cancel and close (" + reason + ")." + ShadowNote(), true, "flatten-all");
			}
		}

		/// <summary>v0.2.14 CANCEL ORDERS (the trader's button): on every connected account, the leader included, cancel each
		/// resting order that is not protecting an open trade. An instrument the account is flat in loses all its orders; one it
		/// is long keeps its sell orders (stop and target) and loses its buy orders (they would add), short the other way round.
		/// Positions are never touched. Returns the summary line (also logged, and an Info card).</summary>
		public static string CancelOrdersKeepProtection(string reason)
		{
			lock (sync)
			{
				DateTime now = DateTime.Now;
				int cancelled = 0, kept = 0, accounts = 0;
				foreach (AccountInfo ai in infos.Values.Where(a => a.Connected && !a.Excluded && a.Account != null).ToList())
				{
					List<Order> working;
					lock (ai.Account.Orders) working = ai.Account.Orders.Where(IsWorking).ToList();
					if (working.Count == 0) continue;
					var sides = new Dictionary<string, MarketPosition>(StringComparer.OrdinalIgnoreCase);
					lock (ai.Account.Positions)
						foreach (Position p in ai.Account.Positions)
							if (p.MarketPosition != MarketPosition.Flat && p.Instrument != null)
								sides[p.Instrument.FullName] = p.MarketPosition;
					var cancel = new List<Order>();
					foreach (Order o in working)
					{
						MarketPosition side;
						bool buy = o.OrderAction == OrderAction.Buy || o.OrderAction == OrderAction.BuyToCover;
						bool protects = o.Instrument != null && sides.TryGetValue(o.Instrument.FullName, out side)
							&& (side == MarketPosition.Long ? !buy : buy);
						if (protects) kept++;
						else cancel.Add(o);
					}
					if (cancel.Count == 0) continue;
					accounts++;
					cancelled += cancel.Count;
					// a full-size order being converted to the micro must not come back as the micro once its cancel lands
					foreach (Order c in cancel) conversions.Remove(OrderKey(c));
					// the engine's own cancels: nothing is copied from this account and nothing re-copied to it for a moment
					ai.SuppressUntil = now.AddSeconds(5);
					ai.LastEngineOrder = now;
					CancelOrders(ai, cancel, reason);
				}
				string summary = cancelled == 0
					? "Cancel orders: nothing to cancel" + (kept > 0 ? " (" + kept + " stop / target order(s) kept on accounts in a trade)" : "") + "."
					: "Cancel orders: cancelled " + cancelled + " order(s) on " + accounts + " account(s)" + (kept > 0 ? ", kept " + kept + " stop / target order(s) on accounts in a trade" : "") + ".";
				Log(summary + " (" + reason + ")" + (ShadowMode ? " SHADOW: nothing sent" : ""));
				RaiseCard(CardSeverity.Info, "", "Orders cancelled", summary + ShadowNote(), false, "cancel-orders");
				return summary;
			}
		}

		/// <summary>One account out, now: cancel its orders, close its position, and exclude it so nothing is copied or fixed on it again.</summary>
		public static void CloseAndExclude(string account)
		{
			lock (sync)
			{
				AccountInfo ai;
				if (!infos.TryGetValue(account, out ai)) return;
				ai.Watch = true;
				pendingExits.RemoveAll(p => p.Account == account);
				Log(account + " CLOSE + WATCH by the trader" + (ShadowMode ? " (shadow: nothing sent, close it by hand)" : ""));
				FlattenAccount(ai, "close, now watch");
				if (ai.IsLeader) { sets.Clear(); flatChecks.Clear(); }
				SaveSettings();
				RaiseCard(CardSeverity.Warning, account, "Closed " + ShortName(account), "Orders cancelled, position closed. It is now watch: rules only, no copying. Click its Role to make it a follower again." + ShadowNote(), false, "closed-" + account);
			}
		}

		public static void SetShadow(bool shadow)
		{
			lock (sync)
			{
				if (ShadowMode == shadow) return;
				ShadowMode = shadow;
				forceReconcile = true;
				Log(shadow ? "SHADOW MODE on: no orders are sent" : "SHADOW MODE OFF: the engine now sends orders" + (TestMode ? " (test mode, Sim accounts only)" : " to LIVE accounts"));
				RaiseCard(shadow ? CardSeverity.Info : CardSeverity.Critical, "", shadow ? "Shadow mode on" : "Live copying on",
					shadow ? "Nothing is sent to any account." : "The engine now sends orders" + (TestMode ? " to Sim accounts." : " to live accounts. Watch the first trades."), !shadow, "shadow-mode");
				SaveSettings();
			}
		}

		public static void SetTestMode(bool test)
		{
			lock (sync)
			{
				if (TestMode == test) return;
				if (infos.Values.Any(a => a.Connected && a.OpenContracts > 0))
				{
					RaiseCard(CardSeverity.Warning, "", "Test mode not changed", "Change it when every account is flat.", false, "testmode-refused");
					return;
				}
				TestMode = test;
				infos.Clear(); sets.Clear(); pendingExits.Clear(); flatChecks.Clear();
				leaderName = "";
				Log(test ? "TEST MODE on: roster is Sim accounts only" : "TEST MODE off: roster is live accounts");
				SaveSettings();
			}
		}

		public static void UpdateCopySettings(bool shadow, bool testMode, double chaseSeconds)
		{
			if (chaseSeconds >= 0) lock (sync) { ChaseSeconds = chaseSeconds; }
			// v0.4.0 rule 9: shadow and test mode switch the risk rules off for live accounts, so not while one is done for the day
			lock (sync)
			{
				if (AnyDoneToday())
				{
					if (shadow && !ShadowMode) { shadow = false; Log("shadow mode NOT turned on: an account is done for the day (try after the day rolls)"); }
					if (testMode && !TestMode) { testMode = false; Log("test mode NOT turned on: an account is done for the day (try after the day rolls)"); }
				}
			}
			SetTestMode(testMode);
			SetShadow(shadow);
			lock (sync) SaveSettings();
		}

		// ---- self test hooks ----
		/// <summary>Self test only: lets the flatten-time flatten run again today.</summary>
		public static void ResetFlattenDay() { lock (sync) { foreach (AccountInfo ai in infos.Values) ai.FlattenedDay = ""; Log("flatten day reset (self test)"); } }

		/// <summary>Self test only: a card asking the trader to do something (push the Sim feed up or down). Replaced by key.</summary>
		public static void Notice(string title, string detail, string key)
		{
			lock (sync) RaiseCard(CardSeverity.Warning, "", title, detail, false, key);
		}

		public static void ClearNotice(string key) { lock (sync) ClearCard(key); }

		/// <summary>Self test only: treat this moment as a fresh trading day for the account (unlocks cap and drawdown, restarts the trailing numbers).</summary>
		public static void TestResetDay(string account)
		{
			lock (sync)
			{
				AccountInfo ai;
				if (!infos.TryGetValue(account, out ai)) return;
				ai.DayKey = DayKeyFor(DateTime.Now); ai.DayStart = ai.Value; ai.DayStartApprox = false;
				ai.EodHigh = ai.Value; ai.Peak = ai.Value; ai.BestDay = double.NaN;
				ai.LockedCapDay = ""; ai.LockedDrawdown = false; ai.LockedPassed = false; ai.LockReason = ""; ai.MicroOnly = false; ai.SitOut = false; ai.StopDay = ""; ai.StopDayWhy = "";
				ai.PayoutLocked = false; ai.PayoutLockCash = double.NaN; ai.PayoutDayStop = "";
				ai.FixAttempts = 0; ai.Rejects = 0; ai.DriftReason = "";
				foreach (Card c in cards.Where(c => c.Account == account && !c.Acked)) c.Acked = true;
				Log(account + " day reset (self test): start " + ai.Value.ToString("N2"));
				SaveState();
			}
		}

		public static void SelfTestDone(string summary, bool allPassed)
		{
			if (allPassed) return;		// a clean run is a log line, not a card
			lock (sync) RaiseCard(CardSeverity.Critical, "", "Self test FAILED", summary + ". Report in the selftest folder.", true, "selftest");
		}

		// ================================================================ roster hooks
		private static void HookAccount(Account a)
		{
			if (a == null || hooked.Any(h => h.Name == a.Name)) return;
			hooked.Add(a);
			a.OrderUpdate += OnOrderUpdate;
			a.PositionUpdate += OnPositionUpdate;
		}

		private static void UnhookAccount(Account a)
		{
			if (a == null) return;
			foreach (Account h in hooked.Where(h => h.Name == a.Name).ToList())
			{
				try { h.OrderUpdate -= OnOrderUpdate; h.PositionUpdate -= OnPositionUpdate; } catch { }
				hooked.Remove(h);
			}
		}

		private static void UnhookAll()
		{
			foreach (Account a in hooked.ToList())
			{
				try { a.OrderUpdate -= OnOrderUpdate; a.PositionUpdate -= OnPositionUpdate; } catch { }
			}
			hooked.Clear();
			StopFeeds();
		}

		private static bool IsTestAccount(Account a)
		{
			string n = a.Name ?? "";
			if (n.Equals("Backtest", StringComparison.OrdinalIgnoreCase)) return false;
			return n.StartsWith("Sim", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Playback", StringComparison.OrdinalIgnoreCase);
		}

		// ================================================================ small helpers
		private static bool IsWorking(Order o)
		{
			return o != null && (o.OrderState == OrderState.Working || o.OrderState == OrderState.Accepted || o.OrderState == OrderState.PartFilled);
		}

		private static bool IsLive(Order o)
		{
			// anything that is not finished: submitted copies count as live until the broker says otherwise
			return o != null && o.OrderState != OrderState.Filled && o.OrderState != OrderState.Cancelled && o.OrderState != OrderState.Rejected && o.OrderState != OrderState.Unknown;
		}

		private static bool IsEngineOrder(Order o)
		{
			string n = o == null ? null : o.Name;
			return n != null && (n.StartsWith(CopyTag) || n == FixTag || n == ChaseTag || n == FlatTag || n == SwapTag || n == HardStopTag || n == TrimTag	// v0.3.0: hard stop, trim
				|| n == BreakEvenTag		// v0.4.19: the breakeven exit (rule 14)
				|| n == DescaleTag);		// v0.5.0: the $500 exit
		}

		private static string OrderKey(Order o) { return o.Account.Name + "|" + (o.OrderId ?? ""); }

		private static bool SameOrder(Order a, Order b)
		{
			if (ReferenceEquals(a, b)) return true;
			return a != null && b != null && !string.IsNullOrEmpty(a.OrderId) && a.OrderId == b.OrderId && a.Account.Name == b.Account.Name;
		}

		private static bool SameShape(Order a, Order b)
		{
			return a.Instrument.FullName == b.Instrument.FullName && a.OrderAction == b.OrderAction && a.OrderType == b.OrderType
				&& Math.Abs(a.LimitPrice - b.LimitPrice) < 1e-9 && Math.Abs(a.StopPrice - b.StopPrice) < 1e-9;
		}

		private static bool IsBuy(OrderAction a) { return a == OrderAction.Buy || a == OrderAction.BuyToCover; }

		private static Position PositionOf(Account acct, Instrument instrument)
		{
			lock (acct.Positions)
				return acct.Positions.FirstOrDefault(p => p.Instrument.FullName == instrument.FullName && p.MarketPosition != MarketPosition.Flat);
		}

		private static int SignedQty(Position p)
		{
			return p == null ? 0 : p.MarketPosition == MarketPosition.Long ? p.Quantity : p.MarketPosition == MarketPosition.Short ? -p.Quantity : 0;
		}

		private static bool IsMicro(Instrument i)
		{
			return MicroMap.ContainsKey(i.MasterInstrument.Name);
		}

		private static string Family(Instrument i)
		{
			string f;
			return MicroMap.TryGetValue(i.MasterInstrument.Name, out f) ? f : i.MasterInstrument.Name.ToUpperInvariant();
		}

		/// <summary>Net position of an account in a product family, minis-equivalent (micro = 1, mini = 10), signed.</summary>
		private static int NetFamily(Account a, string family)
		{
			lock (a.Positions)
				return a.Positions.Where(p => p.MarketPosition != MarketPosition.Flat && Family(p.Instrument) == family)
					.Sum(p => SignedQty(p) * (IsMicro(p.Instrument) ? 1 : 10));
		}

		private static bool IsExitOrder(Account acct, Order o)
		{
			Position p = PositionOf(acct, o.Instrument);
			if (p == null) return false;
			return p.MarketPosition == MarketPosition.Long ? !IsBuy(o.OrderAction) : IsBuy(o.OrderAction);
		}

		/// <summary>Past this account's flatten time and before the day roll: nothing opens, everything closes.</summary>
		private static bool AfterClose(DateTime now, AccountInfo ai)
		{
			return now.TimeOfDay >= FlattenTimeFor(ai) && now.Hour < DayRollHour;
		}

		private static AccountInfo Leader()
		{
			AccountInfo ai;
			return leaderName.Length > 0 && infos.TryGetValue(leaderName, out ai) ? ai : null;
		}

		private static bool ShadowOnce(string key, string line)
		{
			if (!ShadowMode) return false;
			DateTime last;
			if (shadowSaid.TryGetValue(key, out last) && (DateTime.Now - last).TotalSeconds < 30) return true;
			shadowSaid[key] = DateTime.Now;
			Log("SHADOW would " + line);
			return true;
		}

		/// <summary>Can this follower receive orders right now? Fills the reason when not.</summary>
		private static bool FollowerReady(AccountInfo f, DateTime now, out string why)
		{
			why = "";
			if (f.Excluded) { why = "excluded"; return false; }
			if (f.Watch) { why = "watch (rules only)"; return false; }
			if (!f.Connected) { why = "unreachable"; return false; }
			if (f.IsLocked) { why = "locked (" + f.LockReason + ")"; return false; }
			if (f.SitOut) { why = "sits out the rest of the leader's trade, joins the next one"; return false; }
			if (paused) { why = "paused"; return false; }
			if (now < f.SuppressUntil) { why = "just flattened"; return false; }
			if ((now - f.ConnectedSince).TotalSeconds < ConnectStableSeconds) { why = "connection settling"; return false; }
			return true;
		}

		// ================================================================ direction lock and caps
		/// <summary>TPT Rule 6: never leave two accounts on opposite sides of one product family.</summary>
		private static bool DirectionBlocked(AccountInfo tgt, Instrument instr, OrderAction action, int qty, out string why)
		{
			why = "";
			string fam = Family(instr);
			int delta = (IsBuy(action) ? qty : -qty) * (IsMicro(instr) ? 1 : 10);
			int after = NetFamily(tgt.Account, fam) + delta;
			if (after == 0) return false;
			foreach (AccountInfo x in infos.Values)
			{
				if (x == tgt || !x.Connected || x.Excluded || x.Account == null) continue;
				int net = NetFamily(x.Account, fam);
				if (net != 0 && Math.Sign(net) != Math.Sign(after))
				{
					why = "would be " + (after > 0 ? "long" : "short") + " " + fam + " while " + x.Name + " is " + (net > 0 ? "long" : "short");
					return true;
				}
			}
			// v0.2.6: a firm that counts the whole product group (Tradeify) also refuses an opposite position in a
			// related product on any of its accounts, this one included (long ES here while short NQ here or there).
			string grp = HedgeByGroup(tgt) ? GroupOf(instr) : null;
			if (grp == null) return false;
			int dir = Math.Sign(after) * GroupSign(instr);
			foreach (AccountInfo x in infos.Values)
			{
				if (!x.Connected || x.Excluded || x.Account == null || (x != tgt && !SameFirm(x, tgt))) continue;
				foreach (Position p in OpenPositions(x.Account))
				{
					if (GroupOf(p.Instrument) != grp || (x == tgt && Family(p.Instrument) == fam)) continue;	// the target's own position in this product is what 'after' replaces
					int d = Math.Sign(SignedQty(p)) * GroupSign(p.Instrument);
					if (d != 0 && d != dir)
					{
						why = "would be " + (after > 0 ? "long " : "short ") + instr.MasterInstrument.Name + " while " + (x == tgt ? "this account" : x.Name) + " is "
							+ (SignedQty(p) > 0 ? "long " : "short ") + p.Instrument.MasterInstrument.Name + " (" + tgt.FirmDef.Name + " counts the " + grp + " group as one)";
						return true;
					}
				}
			}
			return false;
		}

		// ================================================================ hedging scope (v0.2.6)
		// Product groups from Tradeify's "Hedging & Correlated Products" (2026-08-19), with micros and US rates added.
		// Within a group every product leans the same way except the volatility ones, which lean against the indices.
		private static readonly Dictionary<string, string> ProductGroups = BuildProductGroups();
		private static readonly HashSet<string> InverseProducts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "VX", "VXM", "FVS" };
		private static readonly Dictionary<string, DateTime> hedgeSeen = new Dictionary<string, DateTime>();	// card key -> first seen
		private static readonly HashSet<string> hedgeWarned = new HashSet<string>();							// keys already logged (no log line every tick)
		public static double HedgeWarnSeconds = 5;		// Tradeify's automated check needs a hedge held over 10 s

		private static Dictionary<string, string> BuildProductGroups()
		{
			var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			string[][] table =
			{
				new[] { "equity index", "ES MES NQ MNQ YM MYM RTY M2K EMD NKD FDAX FDXM FDXS FESX FSXE FXXP VX VXM FVS" },
				new[] { "energy", "CL QM MCL NG QG MNG" },
				new[] { "metals", "GC QO MGC SI SIL HG MHG PL PA" },
				new[] { "currencies", "6E M6E 6B M6B 6J MJY 6A M6A 6C MCD 6S" },
				new[] { "interest rates", "FGBL FGBM FGBS FGBX ZN ZB ZF ZT UB TN" },
				new[] { "grains", "ZS ZL ZM ZC ZW" },
				new[] { "livestock", "HE LE GF" },
				new[] { "crypto", "BTC MBT ETH MET" }
			};
			foreach (string[] g in table)
				foreach (string s in g[1].Split(' ')) d[s] = g[0];
			return d;
		}

		private static string GroupOf(Instrument i)
		{
			string g;
			return i != null && i.MasterInstrument != null && ProductGroups.TryGetValue(i.MasterInstrument.Name, out g) ? g : null;
		}

		/// <summary>+1, or -1 for a product that leans against the rest of its group (VIX against the indices).</summary>
		private static int GroupSign(Instrument i)
		{
			return i != null && i.MasterInstrument != null && InverseProducts.Contains(i.MasterInstrument.Name) ? -1 : 1;
		}

		/// <summary>Does this account's firm count a whole product group as one when it looks for hedges? (Take Profit: no.)</summary>
		private static bool HedgeByGroup(AccountInfo ai)
		{
			return ai.Firm == Firm.Custom && ai.FirmDef != null && ai.FirmDef.HedgeGroups;
		}

		/// <summary>Two accounts one firm sees together, so its hedging rule spans both.</summary>
		private static bool SameFirm(AccountInfo a, AccountInfo b)
		{
			if (a.Firm != b.Firm) return false;
			if (a.Firm == Firm.TakeProfitTrader) return true;
			return a.Firm == Firm.Custom && a.FirmDef != null && b.FirmDef != null && a.FirmDef.Id == b.FirmDef.Id;
		}

		private static List<Position> OpenPositions(Account a)
		{
			lock (a.Positions) return a.Positions.Where(p => p.MarketPosition != MarketPosition.Flat).ToList();
		}

		private static string Leg(AccountInfo a, Position p)
		{
			return ShortName(a.Name) + " " + (SignedQty(p) > 0 ? "long " : "short ") + p.Quantity + " " + p.Instrument.MasterInstrument.Name;
		}

		/// <summary>Every tick: opposite positions a firm counts as hedging, across its accounts (one account included):
		/// a hand trade on a watched account, a copy that lagged. Warns only; nothing is closed for this.</summary>
		private static void HedgeScan(DateTime now)
		{
			var found = new Dictionary<string, string[]>();		// card key -> { account, title, detail }
			var legs = new List<KeyValuePair<AccountInfo, Position>>();
			foreach (AccountInfo a in infos.Values.Where(x => x.Connected && !x.Excluded && x.Account != null
				&& (x.Firm == Firm.TakeProfitTrader || (x.Firm == Firm.Custom && x.FirmDef != null))))
				foreach (Position p in OpenPositions(a.Account)) legs.Add(new KeyValuePair<AccountInfo, Position>(a, p));
			for (int i = 0; i < legs.Count; i++)
				for (int j = i + 1; j < legs.Count; j++)
				{
					AccountInfo a = legs[i].Key, b = legs[j].Key;
					Position pa = legs[i].Value, pb = legs[j].Value;
					if (!SameFirm(a, b)) continue;
					string scope;
					int da, db;
					if (Family(pa.Instrument) == Family(pb.Instrument))
					{
						scope = Family(pa.Instrument) + " and its micro";
						da = Math.Sign(SignedQty(pa)); db = Math.Sign(SignedQty(pb));
					}
					else if (HedgeByGroup(a) && GroupOf(pa.Instrument) != null && GroupOf(pa.Instrument) == GroupOf(pb.Instrument))
					{
						scope = "the " + GroupOf(pa.Instrument) + " group";
						da = Math.Sign(SignedQty(pa)) * GroupSign(pa.Instrument); db = Math.Sign(SignedQty(pb)) * GroupSign(pb.Instrument);
					}
					else continue;
					if (da == 0 || db == 0 || da == db) continue;
					string firmName = a.Firm == Firm.TakeProfitTrader ? "Take Profit" : a.FirmDef.Name;
					string key = "hedge-" + (a.FirmDef != null ? a.FirmDef.Id : "tpt") + "-" + scope;
					if (found.ContainsKey(key)) continue;
					found[key] = new[] { a.Name, "Hedge on " + firmName + ": " + Leg(a, pa) + ", " + Leg(b, pb),
						Leg(a, pa) + " and " + Leg(b, pb) + ". " + firmName + " counts opposite positions in " + scope + " as hedging, on one account or across your accounts. Close one side. The engine closed nothing." };
				}
			foreach (var kv in found)
			{
				DateTime since;
				if (!hedgeSeen.TryGetValue(kv.Key, out since)) { hedgeSeen[kv.Key] = now; since = now; }
				if ((now - since).TotalSeconds < HedgeWarnSeconds) continue;
				if (hedgeWarned.Add(kv.Key)) Log("HEDGE " + kv.Value[2]);
				RaiseCard(CardSeverity.Critical, kv.Value[0], kv.Value[1], kv.Value[2], false, kv.Key);
			}
			foreach (string k in hedgeSeen.Keys.Where(x => !found.ContainsKey(x)).ToList())
			{
				hedgeSeen.Remove(k);
				if (hedgeWarned.Remove(k)) Log("hedge resolved: " + k);
				ClearCard(k);
			}
		}

		private static bool CapBlocked(AccountInfo tgt, Instrument instr, int qty, bool exit, out string why)
		{
			why = "";
			if (exit || tgt.Rules == null || tgt.Rules.MaxMinis <= 0) return false;
			int after = tgt.OpenContracts + qty * (IsMicro(instr) ? 1 : 10);
			if (after <= tgt.Rules.MaxMinis * 10) return false;
			why = "would hold " + (after / 10.0) + " minis-equivalent; the cap is " + tgt.Rules.MaxMinis;
			return true;
		}

		// ================================================================ sending orders
		private static Order Send(AccountInfo tgt, Instrument instr, OrderAction action, OrderType type, int qty, double limit, double stop, string oco, string name, TimeInForce tif, DateTime gtd, string logLine)
		{
			if (ShadowOnce("send-" + tgt.Name + "-" + name + "-" + instr.FullName + "-" + action, logLine)) return null;
			Order o = tgt.Account.CreateOrder(instr, action, type, OrderEntry.Manual, tif, qty, limit, stop, oco, name, gtd, null);
			tgt.Account.Submit(new[] { o });
			tgt.LastEngineOrder = DateTime.Now;
			Log(tgt.Name + " <- " + logLine);
			return o;
		}

		private static Order Market(AccountInfo tgt, Instrument instr, OrderAction action, int qty, string name, string why)
		{
			return Send(tgt, instr, action, OrderType.Market, qty, 0, 0, "", name, TimeInForce.Day, Core.Globals.MaxDate,
				name + ": " + action + " " + qty + " " + instr.FullName + " at market (" + why + ")");
		}

		/// <summary>One copy to one follower. Adopts an identical copy already resting there instead of making a second one.</summary>
		private static Order TrySubmitCopy(AccountInfo tgt, CopySet set, Order o, int qty)
		{
			try
			{
				// v0.2.8: the follower's own size of the set's product (the micro on a micros-only account), same price and count
				Instrument instr = TargetFor(tgt, set.Product ?? o.Instrument);
				if (tgt.MicroOnly && !IsMicro(instr))
				{
					Log(tgt.Name + " copy REFUSED: micros only and " + instr.MasterInstrument.Name + " has no micro to convert to");
					RaiseCard(CardSeverity.Warning, tgt.Name, "Copy refused " + ShortName(tgt.Name), instr.FullName + " has no micro, and this account is micros only. Nothing was sent to it.", false, "nomicro-" + tgt.Name);
					return null;
				}
				Order existing;
				lock (tgt.Account.Orders)
					existing = tgt.Account.Orders.FirstOrDefault(c => IsWorking(c) && c.Name == set.Name && c.Instrument.FullName == instr.FullName && c.OrderAction == o.OrderAction && c.OrderType == o.OrderType
						&& Math.Abs(c.LimitPrice - o.LimitPrice) < 1e-9 && Math.Abs(c.StopPrice - o.StopPrice) < 1e-9 && !sets.Any(s => s.Copies.Any(x => SameOrder(x, c))));
				if (existing != null)
				{
					Log(tgt.Name + " already has " + set.Name + " resting; adopted");
					return existing;
				}
				if (o.OrderType == OrderType.Market)
				{
					Order recent;
					lock (tgt.Account.Orders)
						recent = tgt.Account.Orders.FirstOrDefault(c => c.Name == set.Name && c.OrderType == OrderType.Market && c.OrderAction == o.OrderAction
							&& c.Instrument.FullName == instr.FullName && c.OrderState != OrderState.Rejected && Math.Abs((DateTime.Now - c.Time).TotalSeconds) < 5
							&& !sets.Any(s => s.Copies.Any(x => SameOrder(x, c))));
					if (recent != null) return recent;
				}
				string why;
				if (DirectionBlocked(tgt, instr, o.OrderAction, qty, out why))
				{
					Log(tgt.Name + " copy REFUSED by the direction lock: " + why);
					RaiseCard(CardSeverity.Critical, tgt.Name, "Copy refused " + ShortName(tgt.Name), "Direction lock: " + why + ". Nothing was sent to this account.", true, "dirlock-" + tgt.Name);
					return null;
				}
				if (CapBlocked(tgt, instr, qty, set.Exit, out why))
				{
					Log(tgt.Name + " copy REFUSED by the contract cap: " + why);
					RaiseCard(CardSeverity.Critical, tgt.Name, "Copy refused " + ShortName(tgt.Name), "Contract cap: " + why + ". Nothing was sent; the leader is unaffected.", true, "caprefused-" + tgt.Name);
					return null;
				}
				if (tgt.Rejects >= FixRetries && (DateTime.Now - tgt.RejectedAt).TotalSeconds < 30)
				{
					return null;		// the broker keeps rejecting this account; backing off
				}
				// v0.3.0: an entry copy never makes the follower bigger than its own size limit (its room)
				if (!set.Exit && RiskOn)
				{
					int lim = CopyLimit(tgt, instr, o.OrderAction);
					if (qty > lim)
					{
						if (lim <= 0)
						{
							RiskSay("copylimit-" + tgt.Name + "-" + set.Name, tgt.Name + " copy " + set.Name + " held back: at its size limit" + CapWhy(tgt, instr));
							RaiseCard(CardSeverity.Info, tgt.Name, "Copy held back " + ShortName(tgt.Name), set.Name + " was not copied: this account is at its size limit" + CapWhy(tgt, instr) + ".", false, "riskcopy-" + tgt.Name);
							return null;
						}
						Log(tgt.Name + " copy " + set.Name + " cut from " + qty + " to " + lim + " (size limit" + CapWhy(tgt, instr) + ")");
						qty = lim;
					}
				}
				string oco = string.IsNullOrEmpty(o.Oco) ? "" : o.Oco + "_" + tgt.Name;
				if (IsMicro(instr)) EnsurePrices(instr);
				return Send(tgt, instr, o.OrderAction, o.OrderType, qty, o.LimitPrice, o.StopPrice, oco, set.Name, o.TimeInForce, o.Gtd,
					set.Name + ": " + o.OrderAction + " " + qty + " " + instr.FullName + " " + o.OrderType
					+ (o.LimitPrice > 0 ? " limit " + o.LimitPrice : "") + (o.StopPrice > 0 ? " stop " + o.StopPrice : "") + (set.Exit ? " (exit)" : ""));
			}
			catch (Exception ex)
			{
				Log(tgt.Name + " copy FAILED: " + ex.Message);
				RaiseCard(CardSeverity.Critical, tgt.Name, "Copy failed " + ShortName(tgt.Name), ex.Message, true, "copyfail-" + tgt.Name);
				return null;
			}
		}

		private static void CancelOrders(AccountInfo ai, List<Order> orders, string why)
		{
			if (orders.Count == 0) return;
			if (ShadowOnce("cancel-" + ai.Name + "-" + why, "cancel " + orders.Count + " order(s) on " + ai.Name + " (" + why + ")")) return;
			foreach (Order c in orders) ourCancels.Add(OrderKey(c));
			try { ai.Account.Cancel(orders); Log(ai.Name + " <- cancel " + orders.Count + " order(s) (" + why + ")"); }
			catch (Exception ex) { Log(ai.Name + " cancel FAILED: " + ex.Message); }
		}

		/// <summary>Cancel everything and close everything on one account. Used by the rules, the flatten time and Flatten all.</summary>
		private static void FlattenAccount(AccountInfo ai, string why)
		{
			if (ai.Account == null || !ai.Connected) return;
			List<Order> working;
			lock (ai.Account.Orders) working = ai.Account.Orders.Where(IsWorking).ToList();
			List<Instrument> open;
			lock (ai.Account.Positions) open = ai.Account.Positions.Where(p => p.MarketPosition != MarketPosition.Flat).Select(p => p.Instrument).ToList();
			if (working.Count == 0 && open.Count == 0) return;
			if (ShadowOnce("flatten-" + ai.Name, "flatten " + ai.Name + ": cancel " + working.Count + " order(s), close " + open.Count + " position(s) (" + why + ")")) return;
			ai.SuppressUntil = DateTime.Now.AddSeconds(5);
			ai.LastEngineOrder = DateTime.Now;
			try
			{
				if (working.Count > 0) { foreach (Order c in working) ourCancels.Add(OrderKey(c)); ai.Account.Cancel(working); }
				if (open.Count > 0) ai.Account.Flatten(open);
				Log(ai.Name + " <- FLATTEN: cancelled " + working.Count + " order(s), closing " + open.Count + " position(s) (" + why + ")");
			}
			catch (Exception ex)
			{
				Log(ai.Name + " flatten FAILED: " + ex.Message);
				RaiseCard(CardSeverity.Critical, ai.Name, "Flatten failed " + ShortName(ai.Name), ex.Message + " Check the account by hand.", true, "flatfail-" + ai.Name);
			}
		}

		// ================================================================ micros only (v0.2.7 rule, v0.2.8 conversion)
		// Full-size product -> its micro, only where both trade at the SAME price (an order converts at the same price).
		// The micro yields and the JPY / CAD micros quote differently, so they are left out: no conversion for them.
		private static readonly Dictionary<string, string> ConvertMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
		{
			{ "ES", "MES" }, { "NQ", "MNQ" }, { "YM", "MYM" }, { "RTY", "M2K" }, { "CL", "MCL" }, { "GC", "MGC" }, { "SI", "SIL" }, { "HG", "MHG" },
			{ "NG", "MNG" }, { "6E", "M6E" }, { "6A", "M6A" }, { "6B", "M6B" }, { "BTC", "MBT" }, { "ETH", "MET" }
		};
		private static readonly Dictionary<string, Instrument> instrumentCache = new Dictionary<string, Instrument>(StringComparer.OrdinalIgnoreCase);

		/// <summary>The micro of a full-size product ("ES" -> "MES"), or null when none trades at the same price.</summary>
		private static string MicroOf(Instrument i)
		{
			string m;
			return i != null && ConvertMap.TryGetValue(i.MasterInstrument.Name, out m) ? m : null;
		}

		/// <summary>The same contract month in another product: (ES 12-26, "MES") -> MES 12-26. Null when NinjaTrader does not know it.</summary>
		private static Instrument SameMonth(Instrument i, string master)
		{
			string fn = i.FullName ?? "", own = i.MasterInstrument.Name;
			string name = master + (fn.StartsWith(own, StringComparison.OrdinalIgnoreCase) ? fn.Substring(own.Length) : "");
			Instrument r;
			if (instrumentCache.TryGetValue(name, out r)) return r;
			try { r = Instrument.GetInstrument(name); }
			catch { r = null; }
			instrumentCache[name] = r;
			if (r == null) Log("instrument " + name + " not found (the micro of " + fn + ")");
			return r;
		}

		private static Instrument MicroInstrumentFor(Instrument full)
		{
			string m = MicroOf(full);
			return m == null ? null : SameMonth(full, m);
		}

		private static Instrument FullInstrumentFor(Instrument micro)
		{
			if (micro == null) return null;
			foreach (var kv in ConvertMap)
				if (string.Equals(kv.Value, micro.MasterInstrument.Name, StringComparison.OrdinalIgnoreCase)) return SameMonth(micro, kv.Key);
			return null;
		}

		/// <summary>The contract a leader order or position stands for: a micro the engine sent IN PLACE OF full size (the trader
		/// is trading ES from the ES chart, the leader just holds it as MES) stands for the full size. v0.4.8: only then; an MES
		/// trade of the trader's own is MES, micros only or not.</summary>
		private static Instrument ProductOf(AccountInfo leader, Instrument i)
		{
			if (leader != null && i != null && IsMicro(i) && leader.MicroAsFull.Contains(i.FullName))
			{
				Instrument f = FullInstrumentFor(i);
				if (f != null) return f;
			}
			return i;
		}

		/// <summary>What an account holds a product in: the micro while it is micros only, else the product itself.</summary>
		private static Instrument TargetFor(AccountInfo a, Instrument product)
		{
			if (a != null && a.MicroOnly && product != null && !IsMicro(product))
			{
				Instrument m = MicroInstrumentFor(product);
				if (m != null) return m;
			}
			return product;
		}

		/// <summary>Signed contracts of a product the leader stands for: its own position in it, plus its micro of it while
		/// that micro was sent in place of full size (v0.4.8; it was: while micros only).</summary>
		private static int LeaderIntent(AccountInfo leader, Instrument product)
		{
			if (leader == null || leader.Account == null || product == null) return 0;
			int q = SignedQty(PositionOf(leader.Account, product));
			if (!IsMicro(product))
			{
				Instrument m = MicroInstrumentFor(product);
				if (m != null && leader.MicroAsFull.Contains(m.FullName)) q += SignedQty(PositionOf(leader.Account, m));
			}
			return q;
		}

		/// <summary>v0.4.8: the engine is about to send this micro IN PLACE OF full size (Buy / Sell Mkt on the full-size chart, a
		/// converted full-size order, a swapped full-size fill). From now until the account has been out of the micro for
		/// MicroAsFullGraceSeconds, its micro stands for full size to the followers. A micro trade of the trader's own that is
		/// already open stays a micro trade (false): it is never turned into full size.</summary>
		private static bool MarkMicroAsFull(AccountInfo ai, Instrument m)
		{
			if (ai == null || ai.Account == null || m == null) return false;
			string k = ai.Name + "|" + m.FullName;
			if (!ai.MicroAsFull.Contains(m.FullName))
			{
				// a micro trade or order of the trader's own already there (placed in the micro): it stays a micro trade
				bool own = PositionOf(ai.Account, m) != null;
				if (!own) lock (ai.Account.Orders) own = ai.Account.Orders.Any(o => IsLive(o) && o.Instrument.FullName == m.FullName && !IsEngineOrder(o) && o.Name != MicroTag);
				if (own)
				{
					Log(ai.Name + " " + m.FullName + ": a trade or order placed in " + m.MasterInstrument.Name + " is already there, so this stays " + m.MasterInstrument.Name + " for the followers");
					return false;
				}
				ai.MicroAsFull.Add(m.FullName);
				Instrument f = FullInstrumentFor(m);
				Log(ai.Name + " " + m.FullName + " stands for " + (f != null ? f.FullName : "full size") + " until this trade is over (sent in place of " + (f != null ? f.MasterInstrument.Name : "full size") + ")");
				microAsFullDirty = true;
			}
			microAsFullBusy[k] = DateTime.Now;
			return true;
		}

		private static void ForgetMicroAsFull(AccountInfo ai, string micro, string why)
		{
			if (ai == null || !ai.MicroAsFull.Remove(micro)) return;
			microAsFullBusy.Remove(ai.Name + "|" + micro);
			Log(ai.Name + " " + micro + " is " + micro.Split(' ')[0] + " again: " + why);
			microAsFullDirty = true;
		}

		/// <summary>v0.4.8: is this leader order one SubmitConverted sent in place of a full-size order (same object, or the same
		/// account, micro and shape within 30 s: its events can come before Send returns)?</summary>
		private static bool IsConvertedSend(AccountInfo leader, Order o)
		{
			return convertedSends.Any(c => c.Account == leader.Name && c.Micro == o.Instrument.FullName && (ReferenceEquals(c.Order, o)
				|| (c.Action == o.OrderAction && c.Type == o.OrderType && c.Limit == o.LimitPrice && c.Stop == o.StopPrice && c.Qty == o.Quantity)));
		}

		/// <summary>v0.4.8, every tick: a micro that stood for full size is a micro again once the account has held none of it
		/// and had no order in it for MicroAsFullGraceSeconds (longer than the leader-flat check, which still needs it).
		/// Not judged while the connection is down or settling (its position list can be empty then).</summary>
		private static void MicroAsFullTick(DateTime now)
		{
			foreach (AccountInfo ai in infos.Values.Where(a => a.MicroAsFull.Count > 0).ToList())
				foreach (string name in ai.MicroAsFull.ToList())
				{
					string k = ai.Name + "|" + name;
					bool busy = ai.Account == null || !ai.Connected || (now - ai.ConnectedSince).TotalSeconds < ConnectStableSeconds;
					if (!busy) lock (ai.Account.Positions) busy = ai.Account.Positions.Any(p => p.MarketPosition != MarketPosition.Flat && p.Instrument.FullName == name);
					if (!busy) lock (ai.Account.Orders) busy = ai.Account.Orders.Any(o => IsLive(o) && o.Instrument.FullName == name);
					if (!busy) busy = conversions.Values.Any(c => c.Account == ai.Name && c.Micro != null && c.Micro.FullName == name);
					DateTime last;
					if (busy || !microAsFullBusy.TryGetValue(k, out last)) { microAsFullBusy[k] = now; continue; }
					if ((now - last).TotalSeconds >= MicroAsFullGraceSeconds) ForgetMicroAsFull(ai, name, "the trade it stood in for is over");
				}
			convertedSends.RemoveAll(c => (now - c.Since).TotalSeconds > 30);
			if (microAsFullDirty) { microAsFullDirty = false; SaveState(); }
		}

		/// <summary>Does this leader order go against what the leader holds in the product (an exit)?</summary>
		private static bool IsExitIntent(AccountInfo leader, Order o, Instrument product)
		{
			int held = LeaderIntent(leader, product);
			return held != 0 && (held > 0 ? !IsBuy(o.OrderAction) : IsBuy(o.OrderAction));
		}

		/// <summary>The accounts that convert their OWN full-size orders and positions: a micros-only leader or watched account
		/// (traded by hand). A micros-only follower gets its copies in the micro, and reconciliation does the rest.</summary>
		private static bool SelfConverts(AccountInfo ai)
		{
			return ai != null && ai.MicroOnly && !ai.IsLocked && ai.Account != null && ai.Connected && (ai.IsLeader || ai.Watch);
		}

		/// <summary>The order action for the micro, from the micro's own position, as Chart Trader would pick it on a micro chart.</summary>
		private static OrderAction MicroAction(Account a, Instrument m, bool buy)
		{
			int pos = SignedQty(PositionOf(a, m));
			return buy ? (pos < 0 ? OrderAction.BuyToCover : OrderAction.Buy) : (pos > 0 ? OrderAction.Sell : OrderAction.SellShort);
		}

		private static string UseInstead(Instrument i)
		{
			string m = MicroOf(i);
			return m != null ? "It trades as " + m + "." : i.MasterInstrument.Name + " has no micro at the same price; only micro contracts can trade on this account now.";
		}

		/// <summary>Order events on a micros-only leader / watched account (true = handled here, nothing else looks at it). A resting
		/// full-size order is cancelled once the broker has it (Accepted / Working) and re-sent as the micro, same price and count,
		/// when the cancel is confirmed (never both working at once). A market order fills before any cancel could land; the
		/// position it makes is swapped (SwapFullSize).</summary>
		private static bool MicroConvertEvent(OrderEventArgs e, Order o, AccountInfo ai)
		{
			string key = OrderKey(o);
			Conversion cv;
			if (!string.IsNullOrEmpty(o.OrderId) && conversions.TryGetValue(key, out cv))
			{
				if (e.OrderState == OrderState.Cancelled)
				{
					conversions.Remove(key);
					SubmitConverted(ai, cv, o.Quantity - o.Filled);
				}
				else if (e.OrderState == OrderState.Filled || e.OrderState == OrderState.PartFilled)
				{
					if (cv.Set != null) NoteFill(cv.Set);		// the followers' copies still chase as usual
					if (e.OrderState == OrderState.Filled)
					{
						conversions.Remove(key);
						if (cv.Set != null) pendingExits.RemoveAll(p => p.Set == cv.Set);
						Log(ai.Name + " " + cv.From + " order filled before its cancel landed; the fill is swapped for " + cv.Micro.FullName);
					}
				}
				else if (e.OrderState == OrderState.Rejected)
				{
					conversions.Remove(key);
					if (cv.Set != null) CancelSet(cv.Set, null);
				}
				return true;
			}
			if (!SelfConverts(ai) || IsMicro(o.Instrument) || o.OrderType == OrderType.Market || IsEngineOrder(o)) return false;
			if (e.OrderState != OrderState.Accepted && e.OrderState != OrderState.Working) return false;
			if (string.IsNullOrEmpty(o.OrderId) || microCancelled.Contains(key)) return false;
			ConvertOrders(ai, new List<Order> { o });
			return true;
		}

		/// <summary>Cancel full-size resting orders so each can be re-sent as the micro (an order with no micro is just cancelled).</summary>
		private static void ConvertOrders(AccountInfo ai, List<Order> orders)
		{
			var toCancel = new List<Order>();
			foreach (Order o in orders)
			{
				string key = OrderKey(o);
				if (!microCancelled.Add(key)) continue;		// already on its way
				Instrument m = MicroInstrumentFor(o.Instrument);
				string what = o.OrderAction + " " + (o.Quantity - o.Filled) + " " + o.Instrument.FullName + " " + o.OrderType
					+ (o.LimitPrice > 0 ? " limit " + o.LimitPrice : "") + (o.StopPrice > 0 ? " stop " + o.StopPrice : "");
				if (m == null)
				{
					Log(ai.Name + " " + what + (ShadowMode ? " would be" : "") + " cancelled: micros only and no micro to convert to");
					RaiseCard(CardSeverity.Warning, ai.Name, "Order cancelled " + ShortName(ai.Name), what + " was cancelled: this account is micros only until its room is back to "
						+ MicroBackRoom.ToString("N0") + ". " + UseInstead(o.Instrument) + ShadowNote(), false, "microblock-" + ai.Name);
					toCancel.Add(o);
					continue;
				}
				if (ShadowMode) { Log(ai.Name + " SHADOW would convert " + what + " to " + m.FullName); continue; }
				EnsurePrices(m);
				conversions[key] = new Conversion
				{
					Account = ai.Name, From = o.Instrument.FullName, Micro = m, Action = o.OrderAction, Type = o.OrderType, Limit = o.LimitPrice, Stop = o.StopPrice,
					Oco = o.Oco ?? "", Name = o.Name ?? "", Tif = o.TimeInForce, Gtd = o.Gtd, Set = ai.IsLeader ? FindSet(o) : null
				};
				Log(ai.Name + " converting " + what + " to " + m.FullName + " (cancel first; the micro order follows the confirmation)");
				toCancel.Add(o);
			}
			if (toCancel.Count == 0) return;
			if (ai.IsLeader) leaderLastEvent = DateTime.Now;
			CancelOrders(ai, toCancel, "micros only: converting to the micro");
		}

		private static void SubmitConverted(AccountInfo ai, Conversion cv, int qty)
		{
			if (qty <= 0 || ai.Account == null || !ai.Connected) return;
			// an exit stays an exit (at the buffer the micro position may still be filling); an entry takes the micro's own side
			OrderAction action = cv.Action == OrderAction.Sell || cv.Action == OrderAction.BuyToCover ? cv.Action : MicroAction(ai.Account, cv.Micro, IsBuy(cv.Action));
			string oco = cv.Oco.Length > 0 ? cv.Oco + "_M" : "";
			try
			{
				if (ai.IsLeader) leaderLastEvent = DateTime.Now;
				MarkMicroAsFull(ai, cv.Micro);		// v0.4.8
				var sent = new ConvertedSend { Account = ai.Name, Micro = cv.Micro.FullName, Action = action, Type = cv.Type, Limit = cv.Limit, Stop = cv.Stop, Qty = qty, Since = DateTime.Now };
				convertedSends.Add(sent);
				Order mo = Send(ai, cv.Micro, action, cv.Type, qty, cv.Limit, cv.Stop, oco, cv.Name, cv.Tif, cv.Gtd,
					"converted " + cv.From + ": " + action + " " + qty + " " + cv.Micro.FullName + " " + cv.Type + (cv.Limit > 0 ? " limit " + cv.Limit : "") + (cv.Stop > 0 ? " stop " + cv.Stop : ""));
				sent.Order = mo;
				if (cv.Set != null && mo != null) { cv.Set.PendingLeader = mo; cv.Set.PendingSince = DateTime.Now; }
			}
			catch (Exception ex)
			{
				Log(ai.Name + " converted order FAILED: " + ex.Message);
				RaiseCard(CardSeverity.Critical, ai.Name, "Conversion failed " + ShortName(ai.Name), "The " + cv.From + " order was cancelled but the " + cv.Micro.FullName
					+ " order could not be sent (" + ex.Message + "). Place it again.", true, "convfail-" + ai.Name);
				if (cv.Set != null) CancelSet(cv.Set, null);
			}
		}

		/// <summary>Every tick: conversions whose cancel never came back, and converted leader orders that never showed up.</summary>
		private static void ConversionTick(DateTime now)
		{
			foreach (var kv in conversions.Where(c => (now - c.Value.Since).TotalSeconds > 10).ToList())
			{
				conversions.Remove(kv.Key);
				Log("conversion of " + kv.Key + " not confirmed after 10 s; nothing was sent in " + kv.Value.Micro.FullName);
				RaiseCard(CardSeverity.Critical, kv.Value.Account, "Conversion not confirmed", "The cancel of a " + kv.Value.From + " order was never confirmed, so no "
					+ kv.Value.Micro.FullName + " order was sent. Check the account by hand.", true, "conv-" + kv.Key);
			}
			foreach (CopySet s in sets.Where(x => x.PendingLeader != null && (now - x.PendingSince).TotalSeconds > 10)) s.PendingLeader = null;
		}

		/// <summary>A full-size position on a micros-only leader / watched account becomes the same count of the micro: close
		/// the full size and open the micro, both at market, named "Swap" (never copied: a leader's followers already have
		/// the trade in their own size). Not while a market order in either is on its way; at most every 2 s per account.</summary>
		private static void SwapFullSize(AccountInfo ai, Instrument full, int signedQty, DateTime now)
		{
			if (ai.Account == null || !ai.Connected || signedQty == 0) return;
			Instrument m = MicroInstrumentFor(full);
			if (m == null) { CloseFullSize(ai, full, signedQty, now); return; }
			if ((now - ai.LastMicroClose).TotalSeconds < 2) return;
			bool inFlight;
			lock (ai.Account.Orders) inFlight = ai.Account.Orders.Any(o => IsLive(o) && o.OrderType == OrderType.Market && (o.Instrument.FullName == full.FullName || o.Instrument.FullName == m.FullName));
			if (inFlight) return;
			ai.LastMicroClose = now;
			if (ai.IsLeader) leaderLastEvent = now;
			int n = Math.Abs(signedQty);
			string what = (signedQty > 0 ? "long " : "short ") + n + " " + full.FullName;
			if (ShadowOnce("swap-" + ai.Name + "-" + full.FullName, "swap " + what + " for " + m.FullName + " on " + ai.Name + " (micros only)")) return;
			EnsurePrices(m);
			MarkMicroAsFull(ai, m);		// v0.4.8: the micro it becomes stands for the full size (unless a micro trade of the trader's own is open)
			try
			{
				Market(ai, full, signedQty > 0 ? OrderAction.Sell : OrderAction.BuyToCover, n, SwapTag, "micros only: " + what + " swapped for " + m.FullName);
				Market(ai, m, MicroAction(ai.Account, m, signedQty > 0), n, SwapTag, "micros only: " + what + " swapped for " + m.FullName);
			}
			catch (Exception ex)
			{
				Log(ai.Name + " swap FAILED: " + ex.Message);
				RaiseCard(CardSeverity.Critical, ai.Name, "Swap failed " + ShortName(ai.Name), what + " could not be swapped for " + m.FullName + " (" + ex.Message + "). Check the account by hand.", true, "swapfail-" + ai.Name);
				return;
			}
			RaiseCard(CardSeverity.Warning, ai.Name, "Swapped to " + m.MasterInstrument.Name + " " + ShortName(ai.Name),
				what + " filled on a micros-only account, so it was swapped for " + n + " " + m.FullName + " at market (a round trip in " + full.MasterInstrument.Name
				+ "). Chart Trader's Buy Mkt / Sell Mkt and limit or stop orders go straight to " + m.MasterInstrument.Name + ".", false, "microswap-" + ai.Name);
		}

		/// <summary>A full-size position with no micro to swap to: closed at market with NinjaTrader's own Flatten for that
		/// instrument (which also cancels its orders there). At most once every 5 s per account.</summary>
		private static void CloseFullSize(AccountInfo ai, Instrument instr, int signedQty, DateTime now)
		{
			if (ai.Account == null || !ai.Connected || signedQty == 0) return;
			if ((now - ai.LastMicroClose).TotalSeconds < 5) return;
			bool inFlight;
			lock (ai.Account.Orders) inFlight = ai.Account.Orders.Any(o => IsLive(o) && o.OrderType == OrderType.Market && o.Instrument.FullName == instr.FullName);
			if (inFlight) return;
			ai.LastMicroClose = now;
			string what = (signedQty > 0 ? "long " : "short ") + Math.Abs(signedQty) + " " + instr.FullName;
			Log(ai.Name + (ShadowMode ? " SHADOW would close " : " <- close ") + what + " at market: micros only, no micro to swap to");
			if (!ShadowMode)
			{
				try { ai.Account.Flatten(new[] { instr }); }
				catch (Exception ex)
				{
					Log(ai.Name + " close of " + what + " FAILED: " + ex.Message);
					RaiseCard(CardSeverity.Critical, ai.Name, "Close failed " + ShortName(ai.Name), what + " could not be closed (" + ex.Message + "). Close it by hand.", true, "flatfail-" + ai.Name);
					return;
				}
			}
			RaiseCard(CardSeverity.Critical, ai.Name, "Full size closed " + ShortName(ai.Name),
				what + " was opened on a micros-only account and closed at market. " + UseInstead(instr) + " Full size again at " + MicroBackRoom.ToString("N0") + " of room." + ShadowNote(),
				false, "microclose-" + ai.Name);
		}

		/// <summary>Every tick, the backstop for the events on a micros-only leader / watched account: nothing stays full size.</summary>
		private static void EnforceMicro(AccountInfo ai, DateTime now, List<Position> positions)
		{
			if (!SelfConverts(ai)) return;
			foreach (Position p in positions)
				if (!IsMicro(p.Instrument)) SwapFullSize(ai, p.Instrument, SignedQty(p), now);
			List<Order> stray;
			lock (ai.Account.Orders)
				stray = ai.Account.Orders.Where(o => IsWorking(o) && o.OrderType != OrderType.Market && !IsMicro(o.Instrument) && !IsEngineOrder(o)
					&& !string.IsNullOrEmpty(o.OrderId) && !microCancelled.Contains(OrderKey(o))).ToList();
			if (stray.Count > 0) ConvertOrders(ai, stray);
		}

		// ---- the chart side (MicroTradeFlags on a full-size chart catches Chart Trader's Buy Mkt / Sell Mkt / Close) ----
		/// <summary>Buy Mkt / Sell Mkt pressed on a full-size chart for a micros-only leader or watched account: the micro goes out
		/// at market instead, so no full-size order is ever sent. "" = sent; otherwise why not, and the chart lets Chart Trader
		/// send its own order (which the engine then swaps).</summary>
		public static string MicroMarket(string account, Instrument full, bool buy, int qty)
		{
			// v0.4.1: a chart button never waits long on the engine. Busy = nothing is sent (the chart says so; no full size either)
			if (!System.Threading.Monitor.TryEnter(sync, 1000)) return "the copy trader was busy for a second; press it again";
			try
			{
				AccountInfo ai;
				if (account == null || full == null || qty <= 0 || !infos.TryGetValue(account, out ai)) return "unknown account";
				if (!SelfConverts(ai)) return "not a micros-only leader or watched account";
				if (ShadowMode) return "shadow mode";
				Instrument m = MicroInstrumentFor(full);
				if (m == null) return "no micro for " + full.FullName;
				EnsurePrices(m);
				// v0.3.0: the risk rules judge the micro order before anything goes out
				string risk = RiskOn ? EntryRefusal(ai, m, buy, qty, double.NaN, null) : "";
				if (risk.Length > 0)
				{
					Log(ai.Name + " " + (buy ? "Buy" : "Sell") + " Mkt on the " + full.MasterInstrument.Name + " chart refused by the risk rules: " + risk);
					return risk;
				}
				if (ai.IsLeader) leaderLastEvent = DateTime.Now;
				MarkMicroAsFull(ai, m);		// v0.4.8: sent in place of full size (an MES trade of the trader's own already open stays MES)
				string why = (buy ? "Buy" : "Sell") + " Mkt on the " + full.MasterInstrument.Name + " chart";
				int pos = SignedQty(PositionOf(ai.Account, m)), left = qty;
				bool sent = false;
				try
				{
					// close first, then open the rest, as two orders (the same split Chart Trader's reverse uses)
					if (buy && pos < 0) { int c = Math.Min(left, -pos); Market(ai, m, OrderAction.BuyToCover, c, MicroTag, why); left -= c; sent = true; }
					if (!buy && pos > 0) { int c = Math.Min(left, pos); Market(ai, m, OrderAction.Sell, c, MicroTag, why); left -= c; sent = true; }
					if (left > 0) { Market(ai, m, buy ? OrderAction.Buy : OrderAction.SellShort, left, MicroTag, why); sent = true; }
				}
				catch (Exception ex)
				{
					Log(ai.Name + " " + why + " FAILED: " + ex.Message);
					RaiseCard(CardSeverity.Critical, ai.Name, "Order failed " + ShortName(ai.Name), why + ": the " + m.FullName + " order could not be sent (" + ex.Message + ").", true, "micromkt-" + ai.Name);
					return sent ? "" : "failed: " + ex.Message;
				}
				return "";
			}
			finally { System.Threading.Monitor.Exit(sync); }
		}

		/// <summary>Close pressed on a full-size chart for a micros-only leader or watched account: the micro of that product is
		/// closed and its working orders cancelled, as Close does for the chart's own instrument (NinjaTrader's own Flatten).
		/// v0.4.1: returns "" when done (or nothing to close), else why not, for the chart to show.</summary>
		public static string MicroClose(string account, Instrument full)
		{
			// v0.4.1: never a long wait on a chart's thread. Busy for 2 s = the micro is not closed this time; the chart says so
			if (!System.Threading.Monitor.TryEnter(sync, 2000))
			{
				Log("Close on the " + (full != null ? full.MasterInstrument.Name : "?") + " chart for " + account + ": the copy trader was busy, the micro was NOT closed");
				return "the copy trader was busy for 2 seconds";
			}
			try
			{
				AccountInfo ai;
				if (account == null || full == null || !infos.TryGetValue(account, out ai) || !SelfConverts(ai)) return "";
				Instrument m = MicroInstrumentFor(full);
				if (m == null) return "";
				bool any = PositionOf(ai.Account, m) != null;
				lock (ai.Account.Orders) any = any || ai.Account.Orders.Any(o => IsLive(o) && o.Instrument.FullName == m.FullName);
				if (!any) return "";
				if (ShadowOnce("microclose-" + ai.Name, "close " + m.FullName + " on " + ai.Name + " (Close on the " + full.MasterInstrument.Name + " chart)")) return "";
				if (ai.IsLeader) leaderLastEvent = DateTime.Now;
				try
				{
					ai.Account.Flatten(new[] { m });
					Log(ai.Name + " <- Close on the " + full.MasterInstrument.Name + " chart: " + m.FullName + " closed and its orders cancelled");
				}
				catch (Exception ex)
				{
					Log(ai.Name + " Close FAILED: " + ex.Message);
					RaiseCard(CardSeverity.Critical, ai.Name, "Close failed " + ShortName(ai.Name), m.FullName + " could not be closed (" + ex.Message + "). Close it by hand.", true, "flatfail-" + ai.Name);
					return "it could not be closed (" + ex.Message + ")";
				}
				return "";
			}
			finally { System.Threading.Monitor.Exit(sync); }
		}

		// ---- price feeds (v0.2.8): a micro the engine trades gets its own feed, so the rules have a price with no MES chart open ----
		private static readonly Dictionary<string, NinjaTrader.Data.MarketData> priceFeeds = new Dictionary<string, NinjaTrader.Data.MarketData>(StringComparer.OrdinalIgnoreCase);
		private static readonly Dictionary<string, KeyValuePair<double, DateTime>> feedLast = new Dictionary<string, KeyValuePair<double, DateTime>>(StringComparer.OrdinalIgnoreCase);
		private static readonly object feedLock = new object();

		// v0.3.2 (2026-11-18): the feed is created on a pool thread, never under a lock. NinjaTrader's MarketData constructor
		// waits for the instrument's thread; called from the engine tick (inside lock sync, and feedLock) it deadlocked with
		// the ES chart, whose MicroTradeFlags OnRender waits for sync: frozen chart at 07:47, NinjaTrader hung on close and
		// again on start (07:54) while an ES position was open (v0.3.0's RiskLast asks for the ES feed).
		private static void EnsurePrices(Instrument i)
		{
			if (i == null || superseded) return;
			string name = i.FullName;
			lock (feedLock)
			{
				if (priceFeeds.ContainsKey(name)) return;
				priceFeeds[name] = null;		// claimed: one subscription per instrument (null until it exists, or for good if it fails)
			}
			System.Threading.ThreadPool.QueueUserWorkItem(state =>
			{
				try
				{
					if (superseded) return;
					var md = new NinjaTrader.Data.MarketData(i);
					md.Update += OnFeed;
					lock (feedLock) priceFeeds[name] = md;
					Log("price feed on for " + name);
				}
				catch (Exception ex)
				{
					Log("price feed for " + name + " FAILED: " + ex.Message);
				}
			});
		}

		private static void OnFeed(object sender, NinjaTrader.Data.MarketDataEventArgs e)
		{
			if (superseded || e == null || e.Instrument == null || e.Price <= 0) return;
			if (e.MarketDataType == NinjaTrader.Data.MarketDataType.Last)
				lock (feedLock) feedLast[e.Instrument.FullName] = new KeyValuePair<double, DateTime>(e.Price, DateTime.Now);
		}

		/// <summary>The engine's own last price for an instrument and when it came (NaN when it has none).</summary>
		private static double FeedLast(Instrument i, out DateTime when)
		{
			when = DateTime.MinValue;
			if (i == null) return double.NaN;
			KeyValuePair<double, DateTime> v;
			bool found;
			lock (feedLock) found = feedLast.TryGetValue(i.FullName, out v);
			if (!found) return double.NaN;
			when = v.Value;
			return v.Key;
		}

		private static void StopFeeds()
		{
			lock (feedLock)
			{
				foreach (NinjaTrader.Data.MarketData md in priceFeeds.Values)
					if (md != null) { try { md.Update -= OnFeed; } catch { } }
				priceFeeds.Clear();
			}
		}

		/// <summary>A rule fired on this account: lock flags are already set by the caller; this does the broker side.</summary>
		private static void Act(AccountInfo ai, string logLine, CardSeverity sev, string title, string detail)
		{
			Log(ai.Name + " " + (ShadowMode ? "SHADOW would flatten+lock: " : "flatten+lock: ") + logLine);
			if (!ShadowMode) FlattenAccount(ai, title);
			RaiseCard(sev, ai.Name, title, detail, true, "lock-" + ai.Name + "-" + title);
			SaveState();
		}

		// ================================================================ account events (NinjaTrader threads)
		private static void OnOrderUpdate(object sender, OrderEventArgs e)
		{
			if (superseded || e == null || e.Order == null || e.Order.Account == null) return;
			lock (sync)
			{
				try { HandleOrderEvent(e); }
				catch (Exception ex) { Log("order event error: " + ex.Message); }
			}
			FireCardEvents();		// v0.4.1: card listeners outside the engine lock
		}

		private static void OnPositionUpdate(object sender, PositionEventArgs e)
		{
			if (superseded || e == null || e.Position == null || e.Position.Account == null) return;
			lock (sync)
			{
				try { HandlePositionEvent(e); }
				catch (Exception ex) { Log("position event error: " + ex.Message); }
			}
			FireCardEvents();
		}

		private static void HandleOrderEvent(OrderEventArgs e)
		{
			Order o = e.Order;
			AccountInfo ai;
			if (!infos.TryGetValue(o.Account.Name, out ai)) return;
			if (ChaseEvent(e, o)) return;
			if (RiskOrderEvent(e, o, ai)) return;		// v0.3.0: hard stop / trim events, and orders the risk rules refuse (never copied)
			if (MicroConvertEvent(e, o, ai)) return;
			if (IsEngineOrder(o)) { EngineOrderEvent(e, o, ai); return; }
			if (!ai.IsLeader) return;		// a hand order on a follower is drift; reconciliation deals with it
			leaderLastEvent = DateTime.Now;
			LeaderOrderEvent(e, o, ai);
		}

		private static CopySet FindSet(Order o)
		{
			string id = o.OrderId ?? "";
			foreach (CopySet s in sets)
			{
				if (s.LeaderAccount != o.Account.Name) continue;
				if (id.Length > 0 && s.LeaderOrderId == id) { s.Leader = o; return s; }
				// v0.2.8: the micro order a converted leader order became (same object, or same shape within 10 s)
				if (s.PendingLeader != null && (ReferenceEquals(s.PendingLeader, o)
					|| ((DateTime.Now - s.PendingSince).TotalSeconds < 10 && SameShape(s.PendingLeader, o) && s.PendingLeader.Quantity == o.Quantity)))
				{
					s.Leader = o;
					if (id.Length > 0)
					{
						if (s.NameId == null) s.NameId = s.LeaderOrderId;
						s.LeaderOrderId = id;
						s.PendingLeader = null;
						Log("set " + s.Name + " now follows the leader's micro order " + id + " " + o.Instrument.FullName);
					}
					return s;
				}
				// a market order is copied before its id is known: same shape within 5 s is the same order
				if (s.LeaderOrderId.Length == 0 && (DateTime.Now - s.Created).TotalSeconds < 5 && s.Leader != null
					&& s.Leader.Name == o.Name && SameShape(s.Leader, o) && s.Leader.Quantity == o.Quantity)
				{
					s.Leader = o; s.LeaderOrderId = id;
					return s;
				}
			}
			return null;
		}

		private static List<AccountInfo> Followers()
		{
			return infos.Values.Where(a => !a.IsLeader && !a.Excluded && !a.Watch && a.Connected).OrderBy(a => a.Name).ToList();
		}

		private static void LeaderOrderEvent(OrderEventArgs e, Order o, AccountInfo leader)
		{
			DateTime now = DateTime.Now;
			CopySet set = FindSet(o);
			bool ready = o.OrderType == OrderType.Market
				? e.OrderState != OrderState.Initialized && e.OrderState != OrderState.Rejected && e.OrderState != OrderState.Cancelled
				: (e.OrderState == OrderState.Accepted || e.OrderState == OrderState.Working) && !string.IsNullOrEmpty(o.OrderId);

			if (set == null && ready)
			{
				if (now < leader.SuppressUntil || leader.IsLocked) return;		// the engine itself is flattening the leader
				// v0.2.8: a micros-only leader's resting full-size order is being converted; the micro order it becomes is
				// what gets copied. Its full-size MARKET orders are copied as they are (the fill is swapped on the leader only).
				if (leader.MicroOnly && !IsMicro(o.Instrument) && o.OrderType != OrderType.Market) return;
				// v0.2.2: while the leader's connection is down or has just come back, order events are NinjaTrader
				// re-syncing the account's order book, not new instructions. 2026-11-02 09:12:55: the Live connection
				// reconnected after a 3-minute outage, two leader market orders arrived already Filled, and both were
				// copied as fresh market orders to five followers (a round trip the leader had already closed).
				// Reconcile() brings the followers in step from the positions once the connection has settled.
				if (!leader.Connected || (now - leader.ConnectedSince).TotalSeconds < ConnectStableSeconds)
				{
					Log("leader order not copied: " + (leader.Connected ? "leader connection settling" : "leader connection down") + " (" + o.Name + " " + e.OrderState + ", re-sync)");
					return;
				}
				// A market order the engine first sees already filled was not placed just now (a live one shows up as
				// Submitted first); treat it as history unless it is seconds old.
				if (o.OrderType == OrderType.Market && (e.OrderState == OrderState.Filled || e.OrderState == OrderState.PartFilled) && (now - o.Time).TotalSeconds > TransitionSeconds)
				{
					Log("leader order not copied: first seen already " + e.OrderState + " at " + o.Time.ToString("HH:mm:ss") + " (" + o.Name + ", history)");
					return;
				}
				// v0.4.8: an order of the trader's own (not "Micro", not a converted one) in a micro the leader is flat in (apart from
				// this order's own fills) starts a micro trade, even right after a trade sent from the full-size chart ended there.
				// While another order of that trade is still working there, the trade keeps its meaning (no churn) and a card says so.
				if (IsMicro(o.Instrument) && o.Name != MicroTag && leader.MicroAsFull.Contains(o.Instrument.FullName) && !IsConvertedSend(leader, o))
				{
					Position lp = PositionOf(leader.Account, o.Instrument);
					bool flatButThis = lp == null || SignedQty(lp) == (IsBuy(o.OrderAction) ? o.Filled : -o.Filled);
					bool others;
					lock (leader.Account.Orders) others = leader.Account.Orders.Any(x => !ReferenceEquals(x, o) && IsLive(x) && x.Instrument.FullName == o.Instrument.FullName && !IsEngineOrder(x));
					if (flatButThis && !others)
						ForgetMicroAsFull(leader, o.Instrument.FullName, "a new " + o.Instrument.MasterInstrument.Name + " order of your own with the leader flat in it");
					else if (flatButThis)
					{
						Instrument fi = FullInstrumentFor(o.Instrument);
						string fn = fi != null ? fi.MasterInstrument.Name : "full size", mn = o.Instrument.MasterInstrument.Name;
						Log(leader.Name + " " + o.Instrument.FullName + " order copied as " + fn + ": an order sent from the " + fn + " chart is still working in " + mn);
						RaiseCard(CardSeverity.Warning, leader.Name, "Copied as " + fn, "Your " + mn + " order was copied as " + fn + " because an order you sent from the " + fn
							+ " chart is still working in " + mn + ". Cancel that order first to trade " + mn + " as " + mn + ".", false, "mixed-" + leader.Name);
					}
				}
				Instrument product = ProductOf(leader, o.Instrument);
				// v0.4.8: a full-size order on a micros-only leader that holds a micro trade of its own (placed in the micro) is
				// swapped into that micro trade, so the followers get it in the micro too (no ES on them, no churn): MES is MES
				if (leader.MicroOnly && !IsMicro(o.Instrument))
				{
					Instrument lm = MicroInstrumentFor(o.Instrument);
					if (lm != null && !leader.MicroAsFull.Contains(lm.FullName) && PositionOf(leader.Account, lm) != null) product = lm;
				}
				set = new CopySet { Leader = o, LeaderAccount = leader.Name, LeaderOrderId = o.OrderId ?? "", Product = product, Exit = IsExitIntent(leader, o, product), Limit = o.LimitPrice, Stop = o.StopPrice, Qty = o.Quantity };
				sets.Add(set);
				if (paused) { Log("leader order not copied: paused"); return; }
				if (!set.Exit && AfterClose(now, leader))
				{
					Log("leader ENTRY not copied: past the flatten time");
					RaiseCard(CardSeverity.Warning, leader.Name, "Entry not copied", "It is past the flatten time (" + FlattenTimeFor(leader).ToString(@"hh\:mm") + "). Entries are not copied until the day rolls.", false, "afterclose");
					return;
				}
				foreach (AccountInfo tgt in Followers())
				{
					string why;
					if (!FollowerReady(tgt, now, out why)) { Log(tgt.Name + " skipped: " + why); continue; }
					int qty = o.Quantity;
					if (set.Exit)
					{
						Instrument ti = TargetFor(tgt, set.Product);
						Position tp = PositionOf(tgt.Account, ti);
						if (tp == null)
						{
							pendingExits.Add(new PendingExit { Account = tgt.Name, Set = set });
							Log(tgt.Name + " is flat in " + ti.FullName + "; exit queued until it has a position");
							continue;
						}
						qty = Math.Min(qty, tp.Quantity);
					}
					Order copy = TrySubmitCopy(tgt, set, o, qty);
					if (copy != null) set.Copies.Add(copy);
				}
				if (e.OrderState == OrderState.Filled || e.OrderState == OrderState.PartFilled) NoteFill(set);
				return;
			}
			if (set == null) return;
			string key = OrderKey(o);

			if (e.OrderState == OrderState.Cancelled || e.OrderState == OrderState.Rejected)
			{
				pendingChange.Remove(key);
				if (set.Chasing) return;
				sets.Remove(set);
				pendingExits.RemoveAll(p => p.Set == set);
				foreach (var g in set.Copies.Where(IsWorking).GroupBy(c => c.Account.Name))
				{
					AccountInfo tgt;
					if (infos.TryGetValue(g.Key, out tgt)) CancelOrders(tgt, g.ToList(), "leader order " + e.OrderState);
				}
				return;
			}
			if (e.OrderState == OrderState.Filled || e.OrderState == OrderState.PartFilled)
			{
				pendingChange.Remove(key);
				NoteFill(set);
				if (e.OrderState == OrderState.Filled) pendingExits.RemoveAll(p => p.Set == set);
				return;
			}
			if (!ready) return;

			// accepted / working: a changed value means the trader (or the ATM) moved the leader order
			if (!ValuesDiffer(set, o))
			{
				pendingChange.Remove(key);
				PushValues(set, o, leader.Name);		// also catches copies that missed an earlier move
				return;
			}
			if (pendingChange.Contains(key)) return;	// stale values from before our own change
			set.Limit = o.LimitPrice; set.Stop = o.StopPrice;
			if (!set.Exit) set.Qty = o.Quantity;
			PushValues(set, o, leader.Name);
		}

		private static bool ValuesDiffer(CopySet s, Order o)
		{
			return Math.Abs(o.LimitPrice - s.Limit) > 1e-9 || Math.Abs(o.StopPrice - s.Stop) > 1e-9 || o.Quantity != s.Qty;
		}

		/// <summary>Push the set's agreed price and size to every working member except the one that just moved.</summary>
		private static void PushValues(CopySet s, Order except, string movedBy)
		{
			foreach (Order c in new[] { s.Leader }.Concat(s.Copies).ToList())
			{
				if (c == null || SameOrder(c, except) || !IsWorking(c)) continue;
				int qty = s.Qty;
				if (s.Exit && IsEngineOrder(c))
				{
					Position tp = PositionOf(c.Account, c.Instrument);
					if (tp != null) qty = Math.Min(qty, tp.Quantity);
				}
				bool diff = Math.Abs(c.LimitPrice - s.Limit) > 1e-9 || Math.Abs(c.StopPrice - s.Stop) > 1e-9 || c.Quantity != qty;
				if (!diff) continue;
				if (ShadowOnce("move-" + c.Account.Name + "-" + s.Name, "move " + c.Account.Name + " " + s.Name + " to " + qty + (s.Limit > 0 ? " limit " + s.Limit : "") + (s.Stop > 0 ? " stop " + s.Stop : ""))) continue;
				try
				{
					c.LimitPriceChanged = s.Limit;
					c.StopPriceChanged = s.Stop;
					c.QuantityChanged = qty;
					pendingChange.Add(OrderKey(c));
					c.Account.Change(new[] { c });
					Log(c.Account.Name + " <- move (" + movedBy + " moved): " + qty + (s.Limit > 0 ? " limit " + s.Limit : "") + (s.Stop > 0 ? " stop " + s.Stop : ""));
				}
				catch (Exception ex) { Log(c.Account.Name + " move FAILED: " + ex.Message); }
			}
		}

		private static void NoteFill(CopySet s)
		{
			if (s.FirstFill == DateTime.MinValue) s.FirstFill = DateTime.Now;
		}

		/// <summary>Events from orders the engine sent: copies moved or cancelled by hand, fills, rejections.</summary>
		private static void EngineOrderEvent(OrderEventArgs e, Order o, AccountInfo ai)
		{
			string key = OrderKey(o);
			if (e.OrderState == OrderState.Rejected)
			{
				pendingChange.Remove(key);
				ai.Rejects++; ai.RejectedAt = DateTime.Now;
				// OrderEventArgs carries Error (an ErrorCode) and Comment (text); the broker's reason text, when
				// NinjaTrader passes it on, is in Comment. Both are logged so the wording is on record.
				string why = ((e.Comment ?? "").Trim() + (e.Error != ErrorCode.NoError ? " [" + e.Error + "]" : "")).Trim();
				Log(ai.Name + " REJECTED " + o.Name + " " + o.OrderAction + " " + o.Quantity + " " + o.Instrument.FullName + (why.Length > 0 ? ": " + why : ""));
				// v0.2.4: a liquidation-only rejection means the firm has already liquidated the account. Lock it on
				// the first one; nothing is sent to a locked account (no fixes, no copies). A rejected Fix also
				// locks on the first one (a Fix is only sent when the account already differs from the leader, and
				// a broker that refuses it will refuse the retries too). Other rejections lock after FixRetries in
				// a row, so a dead account is never hammered every few seconds.
				bool liqOnly = why.IndexOf("liquidation", StringComparison.OrdinalIgnoreCase) >= 0;
				bool fixReject = o.Name == FixTag;
				if (!ai.IsLocked && (liqOnly || fixReject || ai.Rejects >= FixRetries))
				{
					ai.LockedDrawdown = true;
					ai.LockReason = liqOnly ? "liquidation only (firm)" : fixReject ? "fix rejected" : "rejected " + ai.Rejects + " times";
					Log(ai.Name + " LOCKED: " + ai.LockReason + " - nothing more is sent to this account");
					RaiseCard(CardSeverity.Critical, ai.Name, (liqOnly ? "Liquidated " : "Rejected, locked ") + ShortName(ai.Name),
						(liqOnly ? "The firm has this account in liquidation-only mode. " : fixReject ? "The broker rejected a Fix order (" + (why.Length > 0 ? why : "no reason given") + "). " : "The broker rejected " + ai.Rejects + " orders in a row. ")
						+ "Nothing more is sent to it. Clear the lock in the window only if the firm restores it.", true, "lock-" + ai.Name + "-rejected");
					SaveState();
				}
				else
					RaiseCard(CardSeverity.Critical, ai.Name, "Order rejected " + ShortName(ai.Name), o.Name + " " + o.OrderAction + " " + o.Quantity + " " + o.Instrument.FullName + " was rejected by the broker" + (why.Length > 0 ? " (" + why + ")" : "") + ". Reconciliation will retry.", true, "reject-" + ai.Name);
			}
			CopySet s = sets.FirstOrDefault(x => x.Copies.Any(c => SameOrder(c, o)));
			if (s == null) return;
			int i = s.Copies.FindIndex(c => SameOrder(c, o));
			if (i >= 0 && !ReferenceEquals(s.Copies[i], o)) s.Copies[i] = o;

			if (e.OrderState == OrderState.Filled || e.OrderState == OrderState.PartFilled)
			{
				pendingChange.Remove(key);
				NoteFill(s);
				return;
			}
			if (e.OrderState == OrderState.Cancelled || e.OrderState == OrderState.Rejected)
			{
				pendingChange.Remove(key);
				if (e.OrderState == OrderState.Rejected) { s.Copies.RemoveAt(i); return; }		// reconciliation re-copies after the backoff
				if (ourCancels.Remove(key) || s.Chasing) return;
				// v0.2.4: a copy cancelled outside the engine drops THIS follower from the set. The leader's order
				// and the other copies are left alone. Before this, the whole set was cancelled, leader included:
				// on 2026-11-05 the firm's liquidation cancelled the followers' working orders, the engine read
				// that as a hand cancel, and the live leader lost its exit orders.
				s.Dropped.Add(ai.Name);
				Log(ai.Name + " copy " + s.Name + " cancelled outside the engine; this account leaves the set (leader order untouched)");
				RaiseCard(CardSeverity.Warning, ai.Name, "Copy cancelled " + ShortName(ai.Name), s.Name + " was cancelled on this account, not by the engine. The leader's order stays and this account does not get the copy back. Cancel the leader's order yourself if that was the intent.", false, "dropped-" + ai.Name + "-" + s.Name);
				return;
			}
			if (e.OrderState != OrderState.Working && e.OrderState != OrderState.Accepted) return;
			if (!ValuesDiffer(s, o)) { pendingChange.Remove(key); return; }
			if (pendingChange.Contains(key)) return;
			// the trader moved a copy: it becomes the agreed value for the set
			s.Limit = o.LimitPrice; s.Stop = o.StopPrice;
			if (!s.Exit) s.Qty = o.Quantity;
			PushValues(s, o, ai.Name);
		}

		private static void CancelSet(CopySet s, Order except)
		{
			sets.Remove(s);
			pendingExits.RemoveAll(p => p.Set == s);
			foreach (var g in new[] { s.Leader }.Concat(s.Copies).Where(c => c != null && !SameOrder(c, except) && IsWorking(c)).GroupBy(c => c.Account.Name))
			{
				AccountInfo ai;
				if (infos.TryGetValue(g.Key, out ai)) CancelOrders(ai, g.ToList(), "set cancelled");
			}
		}

		private static void HandlePositionEvent(PositionEventArgs e)
		{
			Account acct = e.Position.Account;
			Instrument instr = e.Position.Instrument;
			AccountInfo ai;
			if (!infos.TryGetValue(acct.Name, out ai)) return;
			// v0.3.0: a closed trade loses its hard stop at once; a new or changed one is judged and gets its hard stop now
			try { RiskPositionEvent(ai, e); }
			catch (Exception ex) { Log(ai.Name + " risk (position) error: " + ex.Message); }
			// v0.2.8: a full-size position on a micros-only leader / watched account is swapped for the micro at once
			if (SelfConverts(ai) && e.MarketPosition != MarketPosition.Flat && !IsMicro(instr))
				SwapFullSize(ai, instr, e.MarketPosition == MarketPosition.Long ? e.Quantity : -e.Quantity, DateTime.Now);
			if (ai.IsLeader)
			{
				leaderLastEvent = DateTime.Now;
				if (e.MarketPosition == MarketPosition.Flat)
					flatChecks.Add(new FlatCheck { Due = DateTime.Now.AddSeconds(FlatDelaySeconds), Instrument = instr });
				return;
			}
			if (e.MarketPosition == MarketPosition.Flat) return;
			// a follower now holds a position: release the exits that were waiting for it
			List<PendingExit> ready = pendingExits.Where(p => p.Account == acct.Name && p.Set.Leader != null && p.Set.Product != null && TargetFor(ai, p.Set.Product).FullName == instr.FullName).ToList();
			pendingExits.RemoveAll(p => ready.Contains(p));
			foreach (PendingExit p in ready)
			{
				if (!IsWorking(p.Set.Leader) || !sets.Contains(p.Set) || p.Set.Dropped.Contains(acct.Name)) continue;
				Order copy = TrySubmitCopy(ai, p.Set, p.Set.Leader, Math.Min(p.Set.Leader.Quantity, e.Quantity));
				if (copy != null) p.Set.Copies.Add(copy);
			}
		}

		// ================================================================ timed work (called from Tick under the lock)
		private static void ReplicationTick(DateTime now)
		{
			RunFlatChecks(now);
			ChaseTick(now);
			ConversionTick(now);
			MicroAsFullTick(now);		// v0.4.8
			// v0.2.9: a follower stopped at the buffer rejoins once the leader's trade is over (leader flat in everything)
			if (infos.Values.Any(a => a.SitOut))
			{
				AccountInfo ld = Leader();
				bool leaderFlat = ld == null || ld.Account == null || !ld.Connected;
				if (!leaderFlat) lock (ld.Account.Positions) leaderFlat = !ld.Account.Positions.Any(p => p.MarketPosition != MarketPosition.Flat);
				if (leaderFlat)
					foreach (AccountInfo a in infos.Values.Where(x => x.SitOut))
					{
						a.SitOut = false;
						ClearCard("sitout-" + a.Name);		// v0.4.17
						Log(a.Name + " back in: the leader is flat, so the next trade is copied" + (a.MicroOnly ? " in the micro" : ""));
					}
			}
			if (forceReconcile || (now - lastReconcile).TotalSeconds >= ReconcileSeconds)
			{
				bool force = forceReconcile;
				forceReconcile = false;
				lastReconcile = now;
				Reconcile(now, force);
			}
			// flatten time: each account closes at its firm's time (or the engine's), once per trading day
			string dayKey = DayKeyFor(now);
			foreach (AccountInfo ai in infos.Values.Where(a => a.Connected && !a.Excluded).ToList())
			{
				if (!AfterClose(now, ai) || ai.FlattenedDay == dayKey) continue;
				ai.FlattenedDay = dayKey;
				bool anything = ai.OpenContracts > 0 || ai.WorkingOrders > 0;
				Log(ai.Name + " flatten time " + FlattenTimeFor(ai).ToString(@"hh\:mm") + (anything ? "" : " (already flat)"));
				if (anything)
				{
					FlattenAccount(ai, "flatten time");
					if (ai.IsLeader) { sets.Clear(); pendingExits.Clear(); flatChecks.Clear(); }
					RaiseCard(CardSeverity.Warning, ai.Name, "Flatten time " + ShortName(ai.Name), "Closed at " + FlattenTimeFor(ai).ToString(@"hh\:mm") + (IsEarlyCloseDay(now) ? " (early-close day)" : "") + ". No entries until the day rolls." + ShadowNote(), true, "flatten-time-" + ai.Name);
				}
				SaveState();
			}
			try { HedgeScan(now); }
			catch (Exception ex) { Log("hedge scan error: " + ex.Message); }
		}

		/// <summary>The leader went flat in an instrument: followers still holding it are closed and their exit copies cancelled.</summary>
		private static void RunFlatChecks(DateTime now)
		{
			foreach (FlatCheck f in flatChecks.Where(x => now >= x.Due).ToList())
			{
				flatChecks.Remove(f);
				AccountInfo leader = Leader();
				if (leader == null || leader.Account == null || PositionOf(leader.Account, f.Instrument) != null) continue;		// re-entered already
				if (paused) continue;
				// v0.2.8: product by product. A micros-only leader that swapped ES for MES is not flat in ES: its MES stands for it.
				Instrument product = ProductOf(leader, f.Instrument);
				if (LeaderIntent(leader, product) != 0) continue;
				bool swapping;
				lock (leader.Account.Orders) swapping = leader.Account.Orders.Any(o => IsLive(o) && o.Name == SwapTag && Family(o.Instrument) == Family(product));
				if (swapping) continue;
				List<Order> exitCopies = sets.Where(s => s.Exit && s.Product != null && s.Product.FullName == product.FullName).SelectMany(s => s.Copies).Where(IsWorking).ToList();
				foreach (AccountInfo a in Followers())
				{
					string why;
					if (!FollowerReady(a, now, out why)) continue;
					List<Order> mine = exitCopies.Where(c => c.Account.Name == a.Name).ToList();
					Instrument ti = TargetFor(a, product);
					// v0.4.19: its own breakeven exit too (it and the close below would both sell: a trade the other way)
					lock (a.Account.Orders) mine.AddRange(a.Account.Orders.Where(o => IsWorking(o) && o.Name == BreakEvenTag && o.Instrument.FullName == ti.FullName));
					if (mine.Count > 0) CancelOrders(a, mine, "leader flat in " + product.FullName);
					Position p = PositionOf(a.Account, ti);
					if (p == null) continue;
					Market(a, ti, p.MarketPosition == MarketPosition.Long ? OrderAction.Sell : OrderAction.BuyToCover, p.Quantity, FlatTag, "leader flat in " + product.FullName);
				}
				pendingExits.RemoveAll(p => p.Set.Product != null && p.Set.Product.FullName == product.FullName);
			}
		}

		/// <summary>ChaseSeconds after the first fill in a set, members still working are cancelled; market follows on the cancel confirmation.</summary>
		private static void ChaseTick(DateTime now)
		{
			if (ChaseSeconds <= 0) return;
			foreach (CopySet s in sets.Where(x => x.FirstFill != DateTime.MinValue && !x.Chasing && (now - x.FirstFill).TotalSeconds >= ChaseSeconds).ToList())
			{
				s.Chasing = true;
				foreach (Order c in new[] { s.Leader }.Concat(s.Copies).Where(IsWorking).ToList())
				{
					if (ShadowOnce("chase-" + c.Account.Name + "-" + s.Name, "chase " + c.Account.Name + " " + s.Name + ": cancel, then market for the unfilled part")) continue;
					Log(c.Account.Name + " <- chase: " + s.Name + " still unfilled " + ChaseSeconds + " s after the first fill; cancelling (market follows once the cancel is confirmed)");
					chaseWaiting[OrderKey(c)] = now;
					try { c.Account.Cancel(new[] { c }); }
					catch (Exception ex) { Log(c.Account.Name + " chase cancel FAILED: " + ex.Message); chaseWaiting.Remove(OrderKey(c)); }
				}
				sets.Remove(s);
				pendingExits.RemoveAll(p => p.Set == s);
			}
			foreach (string k in chaseWaiting.Where(kv => (now - kv.Value).TotalSeconds > 10).Select(kv => kv.Key).ToList())
			{
				chaseWaiting.Remove(k);
				Log("chase: no cancel confirmation for " + k + " after 10 s; NOT sending a market order");
				RaiseCard(CardSeverity.Critical, k.Split('|')[0], "Chase not confirmed", "The cancel of a copy was never confirmed. Nothing was sent blind. Check the account by hand.", true, "chase-" + k);
			}
		}

		private static bool ChaseEvent(OrderEventArgs e, Order o)
		{
			string key = OrderKey(o);
			if (!chaseWaiting.ContainsKey(key)) return false;
			if (e.OrderState == OrderState.Filled) { chaseWaiting.Remove(key); Log(o.Account.Name + " chase: filled before the cancel took"); return true; }
			if (e.OrderState != OrderState.Cancelled && e.OrderState != OrderState.Rejected) return true;
			chaseWaiting.Remove(key);
			int remaining = o.Quantity - o.Filled;
			AccountInfo ai;
			if (remaining <= 0 || !infos.TryGetValue(o.Account.Name, out ai)) return true;
			Market(ai, o.Instrument, o.OrderAction, remaining, ChaseTag, "chase after the leader filled");
			return true;
		}

		// ================================================================ reconciliation (spec 5)
		private static void Reconcile(DateTime now, bool force)
		{
			AccountInfo leader = Leader();
			if (leader == null || !leader.Connected || leader.Account == null)
			{
				if (leader != null && !leader.Connected) RaiseCard(CardSeverity.Warning, leader.Name, "Leader unreachable", "Copying is paused until the leader's connection returns. Followers are left as they are.", false, "leader-down");
				return;
			}
			ClearCard("leader-down");
			// v0.4.17: the leader flat = no trade going on, so no follower is "in" one
			bool leaderFlatNow;
			lock (leader.Account.Positions) leaderFlatNow = !leader.Account.Positions.Any(p => p.MarketPosition != MarketPosition.Flat);
			if (leaderFlatNow && followedSide.Count > 0) followedSide.Clear();
			if ((now - leader.ConnectedSince).TotalSeconds < ConnectStableSeconds && !force) return;
			if (paused) return;
			bool leaderInTransition = (now - leaderLastEvent).TotalSeconds < TransitionSeconds || now < leader.SuppressUntil;

			foreach (AccountInfo f in Followers())
			{
				try
				{
					string why;
					if (!FollowerReady(f, now, out why)) { f.DriftReason = ""; continue; }
					ReconcilePositions(leader, f, now, force, leaderInTransition);
					if (f.SitOut) continue;		// v0.4.17: it just started sitting out; the leader's working orders are not copied to it
					ReconcileOrders(leader, f, now, force);
				}
				catch (Exception ex) { Log(f.Name + " reconcile error: " + ex.Message); }
			}
		}

		private static void ReconcilePositions(AccountInfo leader, AccountInfo f, DateTime now, bool force, bool leaderInTransition)
		{
			// v0.2.8: what the follower should hold, instrument by instrument: each leader position is a product (a
			// micros-only leader's MES stands for ES), held in the follower's own size (the micro while it is micros only).
			var instruments = new Dictionary<string, Instrument>();
			var wantBy = new Dictionary<string, int>();
			List<Position> leaderPositions, followerPositions;
			lock (leader.Account.Positions) leaderPositions = leader.Account.Positions.Where(p => p.MarketPosition != MarketPosition.Flat).ToList();
			lock (f.Account.Positions) followerPositions = f.Account.Positions.Where(p => p.MarketPosition != MarketPosition.Flat).ToList();
			foreach (Position p in leaderPositions)
			{
				Instrument t = TargetFor(f, ProductOf(leader, p.Instrument));
				instruments[t.FullName] = t;
				int w;
				wantBy.TryGetValue(t.FullName, out w);
				wantBy[t.FullName] = w + SignedQty(p);
			}
			foreach (Position p in followerPositions) instruments[p.Instrument.FullName] = p.Instrument;
			// v0.4.17: forget what this follower held in a leader trade that is over (flat in it, or turned the other way)
			string fPre = f.Name + "|";
			foreach (string k in followedSide.Keys.Where(x => x.StartsWith(fPre, StringComparison.OrdinalIgnoreCase)).ToList())
			{
				int lw;
				wantBy.TryGetValue(k.Substring(fPre.Length), out lw);
				if (lw == 0 || Math.Sign(lw) != followedSide[k]) followedSide.Remove(k);
			}

			bool anyDrift = false;
			foreach (Instrument instr in instruments.Values)
			{
				int want;
				wantBy.TryGetValue(instr.FullName, out want);
				int have = SignedQty(PositionOf(f.Account, instr));
				want = RiskClampWant(f, instr, want, have);		// v0.3.0: never fixed up past the follower's own size limit
				string sideKey = f.Name + "|" + instr.FullName;		// v0.4.17: this follower is in the leader's trade
				if (want != 0 && have != 0 && Math.Sign(have) == Math.Sign(want)) followedSide[sideKey] = Math.Sign(want);
				int diff = want - have;
				if (diff == 0) continue;
				anyDrift = true;
				// in flight? the leader just acted, we just sent something, or a market order is still working
				bool inFlight;
				lock (f.Account.Orders) inFlight = f.Account.Orders.Any(o => IsLive(o) && o.Instrument.FullName == instr.FullName && (o.OrderType == OrderType.Market || o.Name == FixTag || o.Name == FlatTag || o.Name == ChaseTag || o.Name == SwapTag || o.Name == TrimTag));
				if (inFlight) continue;
				if (!force && (leaderInTransition || (now - f.LastEngineOrder).TotalSeconds < TransitionSeconds)) continue;
				if (!force && (now - f.LastFix).TotalSeconds < (f.FixAttempts >= FixRetries ? 30 : FixRetrySeconds)) continue;
				// after the close only reductions are allowed (everything should be flat anyway)
				if (AfterClose(now, f) && Math.Abs(want) > Math.Abs(have)) continue;
				// v0.4.17 (2026-12-10: the fixer kept buying 4 MES back into accounts the firm had just liquidated): a follower
				// that held the leader's trade and is flat now while the leader is still in (its own stop, the firm's
				// liquidation, a close by hand) is not bought back in. It sits out the rest of that trade and joins the next.
				int heldSide;
				if (!CopySelfTest.Running && want != 0 && have == 0 && followedSide.TryGetValue(sideKey, out heldSide) && heldSide == Math.Sign(want))	// v0.5.0: copier safety, kept with the rules off
				{
					f.SitOut = true;
					f.FixAttempts = 0; f.DriftReason = "";
					followedSide.Remove(sideKey);
					List<Order> left;
					lock (f.Account.Orders) left = f.Account.Orders.Where(o => IsWorking(o) && o.Instrument.FullName == instr.FullName && o.Name != HardStopTag).ToList();
					if (left.Count > 0) CancelOrders(f, left, "sits out the leader's trade");
					Log(f.Name + " SITS OUT the rest of the leader's trade: its " + instr.FullName + " position was closed (its own stop, the firm, or by hand) while the leader is still "
						+ Describe(want) + ". Not bought back in; it joins the next trade.");
					RaiseCard(CardSeverity.Info, f.Name, "Sits out " + ShortName(f.Name), "Its " + instr.FullName + " position was closed while the leader stayed in (its own stop, the firm's liquidation, or by hand). "
						+ "It is not bought back in: it joins the leader's next trade." + ShadowNote(), false, "sitout-" + f.Name);
					SaveState();
					return;
				}

				if (ShadowOnce("fix-" + f.Name + "-" + instr.FullName, "fix " + f.Name + " " + instr.FullName + ": has " + have + ", leader has " + want)) continue;
				f.LastFix = now; f.FixAttempts++;
				string reason = "leader " + Describe(want) + ", " + ShortName(f.Name) + " " + Describe(have);
				// close the wrong side first, then open the right side, as two orders (never one order that crosses)
				int closeQty = have != 0 && Math.Sign(have) != Math.Sign(want) ? Math.Abs(have) : (Math.Abs(have) > Math.Abs(want) && Math.Sign(have) == Math.Sign(want) ? Math.Abs(have) - Math.Abs(want) : 0);
				if (closeQty > 0)
					Market(f, instr, have > 0 ? OrderAction.Sell : OrderAction.BuyToCover, closeQty, FixTag, reason);
				int openQty = Math.Sign(have) != Math.Sign(want) || have == 0 ? Math.Abs(want) : (Math.Abs(want) > Math.Abs(have) ? Math.Abs(want) - Math.Abs(have) : 0);
				if (openQty > 0 && want != 0)
				{
					string dl;
					if (f.MicroOnly && !IsMicro(instr))
						Log(f.Name + " fix open REFUSED: micros only and " + instr.MasterInstrument.Name + " has no micro");
					else if (DirectionBlocked(f, instr, want > 0 ? OrderAction.Buy : OrderAction.SellShort, openQty, out dl))
						Log(f.Name + " fix open REFUSED by the direction lock: " + dl);
					else
						Market(f, instr, want > 0 ? OrderAction.Buy : OrderAction.SellShort, openQty, FixTag, reason);
				}
				double leaderAvg = PositionOf(leader.Account, instr) != null ? PositionOf(leader.Account, instr).AveragePrice : double.NaN;
				double last = instr.MarketData != null && instr.MarketData.Last != null ? instr.MarketData.Last.Price : double.NaN;
				string cost = double.IsNaN(leaderAvg) || double.IsNaN(last) ? "" : " Leader average " + leaderAvg.ToString("N2") + ", market now " + last.ToString("N2") + ".";
				RaiseCard(f.FixAttempts >= FixRetries ? CardSeverity.Critical : CardSeverity.Warning, f.Name, "Fixed " + ShortName(f.Name) + " (" + f.FixAttempts + ")",
					instr.FullName + ": " + reason + ". Sent " + (closeQty > 0 ? "close " + closeQty : "") + (closeQty > 0 && openQty > 0 ? " then " : "") + (openQty > 0 ? "open " + openQty : "") + " at market." + cost, f.FixAttempts >= FixRetries, "fix-" + f.Name + "-" + instr.FullName);
				if (f.FixAttempts >= FixRetries) f.DriftReason = "fix not taking (" + f.FixAttempts + " tries)";
			}
			if (!anyDrift)
			{
				if (f.FixAttempts > 0) Log(f.Name + " in step with the leader again");
				f.FixAttempts = 0; f.DriftReason = ""; f.Rejects = 0;
				foreach (string k in cards.Where(c => c.Key != null && c.Key.StartsWith("fix-" + f.Name + "-") && !c.Acked && !c.Sticky).Select(c => c.Key).ToList()) ClearCard(k);
			}
		}

		private static string Describe(int signed)
		{
			return signed == 0 ? "flat" : (signed > 0 ? "long " : "short ") + Math.Abs(signed);
		}

		/// <summary>Working orders: every leader order has a live copy on the follower; nothing else is working there.</summary>
		private static void ReconcileOrders(AccountInfo leader, AccountInfo f, DateTime now, bool force)
		{
			List<Order> leaderWorking, followerWorking;
			// v0.2.8: a micros-only leader's resting full-size orders are being converted; the micro orders they become are the ones to copy
			lock (leader.Account.Orders) leaderWorking = leader.Account.Orders.Where(o => IsLive(o) && o.OrderState != OrderState.Initialized && !IsEngineOrder(o) && !string.IsNullOrEmpty(o.OrderId)
				&& !(leader.MicroOnly && !IsMicro(o.Instrument) && o.OrderType != OrderType.Market)).ToList();
			lock (f.Account.Orders) followerWorking = f.Account.Orders.Where(IsWorking).ToList();
			bool settled = force || ((now - f.LastEngineOrder).TotalSeconds >= TransitionSeconds && (now - leaderLastEvent).TotalSeconds >= TransitionSeconds);

			var wanted = new HashSet<string>();
			var wantedInstr = new Dictionary<string, string>();		// copy name -> the instrument this follower should hold it in
			// a set whose leader order is between its full-size cancel and its micro replacement keeps its copies
			foreach (CopySet s in sets.Where(x => x.PendingLeader != null || conversions.Values.Any(c => c.Set == x))) wanted.Add(s.Name);
			bool leaderHasStop = false, followerHasStop = false;
			foreach (Order lo in leaderWorking)
			{
				CopySet s = FindSet(lo);
				if (s == null)
				{
					Instrument product = ProductOf(leader, lo.Instrument);
					s = new CopySet { Leader = lo, LeaderAccount = leader.Name, LeaderOrderId = lo.OrderId, Product = product, Exit = IsExitIntent(leader, lo, product), Limit = lo.LimitPrice, Stop = lo.StopPrice, Qty = lo.Quantity };
					sets.Add(s);
					Log("adopted leader order " + lo.OrderId + " " + lo.OrderAction + " " + lo.Quantity + " " + lo.Instrument.FullName + " " + lo.OrderType + (product.FullName != lo.Instrument.FullName ? " (stands for " + product.FullName + ")" : ""));
				}
				if (s.Product == null) s.Product = ProductOf(leader, lo.Instrument);
				wanted.Add(s.Name);
				if (s.Exit && (lo.OrderType == OrderType.StopMarket || lo.OrderType == OrderType.StopLimit)) leaderHasStop = true;
				Instrument want = TargetFor(f, s.Product);
				Order copy = s.Copies.FirstOrDefault(c => c.Account.Name == f.Name && IsLive(c));
				// v0.2.8: a copy in the wrong size (ES on an account that went micros only, MES on one back to full size) is replaced
				if (copy != null && copy.Instrument.FullName != want.FullName && settled && !s.Chasing)
				{
					s.Copies.Remove(copy);
					CancelOrders(f, new List<Order> { copy }, "copy in " + copy.Instrument.FullName + ", this account trades " + want.FullName + " now");
					f.LastEngineOrder = now;		// the new copy waits until the cancel has landed (next settled pass)
					continue;
				}
				wantedInstr[s.Name] = want.FullName;
				if (copy == null)
				{
					Order resting = followerWorking.FirstOrDefault(c => c.Name == s.Name && c.Instrument.FullName == want.FullName);
					if (resting != null) { s.Copies.Add(resting); copy = resting; Log(f.Name + " re-linked " + s.Name); }
				}
				if (copy != null)
				{
					if (s.Exit && (copy.OrderType == OrderType.StopMarket || copy.OrderType == OrderType.StopLimit)) followerHasStop = true;
					continue;
				}
				if (!settled || s.Chasing || s.Dropped.Contains(f.Name)) continue;
				if (pendingExits.Any(p => p.Account == f.Name && p.Set == s)) continue;
				int qty = lo.Quantity;
				if (s.Exit)
				{
					Position tp = PositionOf(f.Account, want);
					if (tp == null) continue;
					qty = Math.Min(qty, tp.Quantity);
				}
				else if (AfterClose(now, f)) continue;
				Order made = TrySubmitCopy(f, s, lo, qty);
				if (made != null) { s.Copies.Add(made); Log(f.Name + " missing copy of leader order " + lo.OrderId + " sent by reconciliation"); }
			}

			if (!settled) return;
			// extras: hand orders on a follower are undone; copies whose leader order is gone are cancelled
			var extras = new List<Order>();
			foreach (Order c in followerWorking)
			{
				if (c.Name == FixTag || c.Name == ChaseTag || c.Name == FlatTag || c.Name == SwapTag || c.Name == HardStopTag || c.Name == TrimTag) continue;	// v0.3.0: the follower's own hard stop stays
				if (c.Name == BreakEvenTag || c.Name == DescaleTag) continue;		// v0.4.19: so does its own breakeven exit (rule 14); v0.5.0: the $500 exit
				if (c.Name != null && c.Name.StartsWith(CopyTag))
				{
					string wi;
					if (!wanted.Contains(c.Name) || (wantedInstr.TryGetValue(c.Name, out wi) && wi != c.Instrument.FullName)) extras.Add(c);		// v0.2.8: or in the wrong size
					continue;
				}
				if (handCancelled.Add(OrderKey(c)))
				{
					extras.Add(c);
					RaiseCard(CardSeverity.Warning, f.Name, "Hand order undone " + ShortName(f.Name), c.OrderAction + " " + c.Quantity + " " + c.Instrument.FullName + " " + c.OrderType + " was placed on a follower by hand. The leader has no such order, so it was cancelled.", false, "hand-" + f.Name);
				}
			}
			if (extras.Count > 0) CancelOrders(f, extras, "not on the leader");

			// unprotected: the follower holds a position, the leader has a stop, the follower does not
			bool hasPosition;
			lock (f.Account.Positions) hasPosition = f.Account.Positions.Any(p => p.MarketPosition != MarketPosition.Flat);
			if (hasPosition && leaderHasStop && !followerHasStop)
			{
				if (f.UnprotectedSince == DateTime.MinValue) f.UnprotectedSince = now;
				else if ((now - f.UnprotectedSince).TotalSeconds >= UnprotectedSeconds)
					RaiseCard(CardSeverity.Critical, f.Name, "No stop on " + ShortName(f.Name), "This account holds a position with no stop while the leader has one. The engine is trying to copy it; check the account.", true, "unprotected-" + f.Name);
			}
			else
			{
				f.UnprotectedSince = DateTime.MinValue;
				ClearCard("unprotected-" + f.Name);
			}
		}

		/// <summary>The copy state shown in the grid, after the rules have had their say.</summary>
		private static void ApplyCopyState(AccountInfo ai)
		{
			if (ai.IsLocked) { ai.State = AccountState.Locked; ai.StateReason = ai.LockReason; return; }
			if (ai.MicroOnly)
			{
				ai.State = AccountState.Micro;
				ai.StateReason = (ai.SmallForced ? "MES only, always (small account)" : "micros only; full size again at room " + MicroBackRoom.ToString("N0") + FloorNote(ai) + " when flat")
					+ (ai.IsLeader ? " · leading (followers keep their size)" : ai.Watch ? " · watch (ES orders become MES)"
						: ai.SitOut ? " · stopped: sits out this trade, joins the next one in MES" : " · copies come in MES")
					+ (!ai.IsLeader && ai.DriftReason.Length > 0 ? " · " + ai.DriftReason : "") + (paused ? " · paused" : "") + (ShadowMode ? " · shadow" : "");
				return;
			}
			if (ai.Watch && !ai.IsLeader) { ai.State = AccountState.Connected; ai.StateReason = "watch: rules only" + (ShadowMode ? " · shadow" : ""); return; }
			if (paused) { ai.State = AccountState.Paused; ai.StateReason = "paused"; return; }
			if (!ai.IsLeader && ai.SitOut) { ai.State = AccountState.Connected; ai.StateReason = "sits out the rest of the leader's trade, joins the next one" + (ShadowMode ? " · shadow" : ""); return; }		// v0.4.17
			if (!ai.IsLeader && ai.DriftReason.Length > 0) { ai.State = AccountState.Drifting; ai.StateReason = ai.DriftReason; return; }
			AccountInfo leader = Leader();
			bool copying = !ShadowMode && leader != null && leader.Connected;
			ai.State = copying ? AccountState.Copying : AccountState.Connected;
			ai.StateReason = ShadowMode ? "shadow" : copying ? (ai.IsLeader ? "leading" : "") : "no leader";
		}
	}
}
