// EvansCopyTrader v0.3.0 (2026-11-17) — risk rules from the trader's own trade history
// (Public copy: dollar results, fills and account details from the trader's own accounts are left out of these
// comments. The trade history and the study scripts are private and not included.)
//
// The 2026-11-17 study of the trader's own trades (the Tradeify accounts since 11/05 and the older accounts, mostly
// Take Profit Trader): about one decision in twenty went 35-46 points against, and holding one
// of those is what ends an account; adding to a loser is where the money was lost. Replaying the Tradeify decisions
// 20,000 times on a 50K eval: rules 1-4 blew far fewer evals than the trades as taken. The trader approved all
// five on 2026-11-17 (15 points, $1,000, done for the day after a stop).
//
//  1. HARD STOP. Every open position gets a resting stop-market order named "HardStop", HardStopPoints from its
//     average entry (ES and MES; other products the same dollars per contract, $750 per full-size contract at 15).
//     It only ever moves closer: dragged further away it is put back, dragged closer it stays there, cancelled it
//     comes back StopReplaceSeconds later. If there is none (rejected, cancelled) and the price is past it, or the
//     order has not closed the trade BackstopSeconds after the price got there, the engine closes the position at
//     market (NinjaTrader's own Flatten for that instrument). A flat instrument loses its HardStop at once: a stop
//     resting with no position would open a trade.
//     v0.4.7 (2026-12-02): on an account with at least MicroBackRoom ($1,000) of room, a MICRO position's stop is one
//     full-size stop in dollars for the whole position ($750: 1 MES 150 points, 5 MES 30, 10 or more 15); under that
//     room it stays 15 points. A fill is a stop-out when it is at or past that full stop's own (rounded) price.
//     v0.4.9 (2026-12-03, the trader: "for MES the 15 point doesn't count ... in the MES we have $750 before a close of
//     trade or for a lockout"): a MICRO position's stop is $750 for the whole position on EVERY account, any room (1 MES
//     150 points, 2 MES 75, 10 MES 15), or what the account can lose before the drawdown buffer when that is less
//     (MicroStopDollars). Scaling in on a micro is allowed, against the trade too: each add moves the one stop closer, and
//     an add that would put it at or past the price is refused. A follower stopped by its own smaller (room) stop is done
//     for the day on its own; only the leader's stop-out or a full $750 stop ends the day for the whole firm (AllDoneFor).
//     2026-12-03 08:55: four followers' 15-point MES stops filled, rule 8 locked everything and closed the leader, whose
//     own stop was 150 points away.
//  2. ROOM. Full size (ES) only while the room is at least MicroBackRoom ($1,000). A full 15-point ES stop costs about
//     $768, so with that much room no single trade can end the account. A flat account under it trades micros only
//     (the v0.2.8 conversion: ES orders become MES); it goes back to ES once flat with the room again. An ES trade
//     already open keeps running under its hard stop (closing it early would be a tighter stop, which the study shows
//     costs more than it saves).
//  3. NEVER ADD TO A LOSER. An order that adds to a position at a worse price than its average entry is refused: a
//     limit or stop is cancelled as soon as the broker accepts it; Buy Mkt / Sell Mkt on a chart running
//     MicroTradeFlags is never sent; anything else that fills (hotkeys, the DOM) has the added contracts closed at
//     market ("Trim").
//  4. SIZE. At most 1 contract, 2 with SecondContractRoom ($1,800) of room. Room here is cash above the minimum
//     balance (an open trade's P&L left out); unknown room = 1 contract. v0.4.6 (2026-12-02): a micro is a tenth of a
//     contract (10 MES = 1 ES, so 10 or 20 MES), so a full 15-point stop on 10 MES costs the same $750 as on 1 ES; under
//     MicroBackRoom it stays 1 micro, and the other size of the product already open counts against it. Only growth
//     is refused: a position that is already bigger (the room shrank) is never cut.
//  5. DONE FOR THE DAY after a stop-out: the FULL hard stop filling (HardStopPoints from the entry or worse; v0.3.3: a
//     stop the trader moved closer is an ordinary loss), its market backstop, or the drawdown buffer stop.
//     The account is locked (everything closed, nothing opens) until the 16:00 day roll, and the lock cannot be
//     cleared by hand.
//
// Rules 1 and 5 apply to every account. Rules 3 and 4 judge the accounts traded by hand (the leader, watched
// accounts, and every account while no leader is set); followers get them through the leader, and their copies and
// fixes are never larger than their own size limit. All of it pauses while the self test runs.
//
// v0.4.0 (2026-11-20), after the 2026-11-19 tilt day: a hard stop on one account, the next account traded a minute
// later and was stopped, the next one a minute after that took six trades in 26 minutes, each closed by hand before
// its stop, a loss across the three. Rule 5 locked one account at a time and never saw the hand exits. The
// trader approved all four (2026-11-20):
//  6. DAILY LOSS LIMIT: an account down DailyLossLimit ($750, one full stop) today, counting the open trade after
//     its exit cost, is closed and done for the day.
//  7. START-BALANCE FLOOR: once the account is worth its start balance + FloorArmProfit ($750, an open trade counts;
//     an end-of-day high that already got there counts the first time this build sees the account), the start balance
//     is a floor. Reaching it closes the account and ends the day. The room rule (rule 2) and the size rule (rule 4)
//     still measure from the firm's level (2026-11-25: the simulation on the trader's own trades showed measuring them
//     from the floor roughly doubled the time to pass or get paid, for 1.4% instead of 2.6% blown in 60 days; the
//     trader chose the firm's level). Once it has stopped the account it switches off and comes
//     back when the account is worth start + FloorArmProfit again (at the floor the account would have no room to
//     ever trade again).
//     Rules 6 and 7 move the resting hard stop up to their price ("the line"), so the exchange holds them even if
//     NinjaTrader hangs (2026-11-18). An account flat within LineFlatSlack of the line is done too; positions in two
//     instruments at once are closed at market at the line.
//  8. ONE DONE = ALL DONE: any account done for the day (rules 5-7, or the drawdown buffer stop) locks every account
//     AT THE SAME PROP FIRM until the day roll (v0.4.3, 2026-12-01: each firm is independent; other firms trade on). Their resting orders go at once; a trade still open on one is closed within 30 s (its own
//     hard stop may be filling right then, and two closes in flight would open a trade the other way).
//  9. NO WAY OUT ON A BAD DAY: these locks can't be cleared by hand; a looser risk setting waits for the next trading
//     day (tighter applies at once); shadow and test mode, which switch the rules off, can't be turned on while an
//     account is done for the day.
//
// v0.4.12 (2026-12-03): SMALL ACCOUNTS. The trader bought Tradeify Select 25K evaluations ($1,000 end-of-day drawdown) to
// trade MES and scale in "with a lot of drawdown"; the dollar rules above were sized for a 50K ($2,000). An account whose
// firm drawdown is SmallDrawdown ($1,000) or less (SmallAccount) trades MES only, always (ES orders go to it as MES); its
// MES position may lose all but DrawdownBuffer ($200) of the drawdown, $800 for the whole position, and that is its daily
// loss limit too; a line DrawdownBuffer above the firm's liquidation level pulls the stop closer when the room is less
// (RiskLevel, kind "buffer"); an evaluation has no start-balance floor (the firm's trailing drawdown is the only floor).
// The trader chose all of it (2026-12-03: "$800: all but $200", "start-balance floor off on 25K evals").
//
// v0.4.17 (2026-12-10), after the 12-10 blow-up (one MES long ladder, four buys against the trade, closed when the firm
// liquidated the accounts). The study of the trader's decisions since July: of the trades that went 50+ points
// against the FIRST entry, 0 of 12 came back to it (40+: 1 of 20); held over 2 hours they lost; adds 15 points apart
// risked less on a full ladder than adds at 10, and blew evals about half as often in the simulation. The trader approved
// (2026-12-10: "ok install all these rules"):
// 10. MES STOP: one resting stop for the whole MES position, MicroStopPoints (50) from the FIRST entry (adds never move
//     it; it only moves closer). No daily loss limit, floor or buffer line in MES, and a filled MES stop does NOT end
//     the day. A follower whose position closes while the leader stays in (its own stop, the firm, by hand) sits out
//     the rest of that trade (SitOut) instead of being bought back in.
// 11. MES SIZE: at most MaxMicros (5); adds against the trade ScaleInSpacing (15) points past the furthest fill.
// 12. HOURS: no new ES/MES trade 07:30-08:00 MT or 14:00-16:00 MT (adds and exits are fine).
// These are fixed in the code, not in the settings window. Changed during the day, a change applies the next day.
// v0.4.18 (2026-12-10 14:35 MT): the evening session is open again. The trader: "open it for trading in the evenings
// after the new day starts at 4pm mst ... open it starting today". Rule 12 used to block 14:00 to midnight; now only
// 14:00-16:00 (16:00 MT = the market reopens and the trading day rolls, DayRollHour). Their own history had 16:00-24:00
// as the worst time of day; told, they chose to open it.
// v0.4.19 (2026-12-15): the next add level for the chart. The trader, after three adds were refused by the spacing
// rule: "i need like a subtle way to know where the next 15 point scale is on the chart".
// Every tick the engine works out, per account and micro position, the highest (long) / lowest (short) price where an add
// against the trade passes rule 11 - ScaleInSpacing past the furthest fill and that far from the trader's working adds - and
// MicroTradeFlags (v1.4.0) draws it. No level once the position plus its working adds reach the size limit.
// Same version, after the 2026-12-15 tilt day. The leader account's MES long was stopped out, and the trader went long
// again 43 SECONDS later; that trade was up 34.75 points, was added to twice, missed breakeven by 0.75 point and was
// flattened at the daily close for a loss on every account. The trader asked for more protection. Their own trades:
// re-entries within 15 minutes after a loss lost money on average; waiting 15+ minutes made money. Closing every trade
// held with 2+ contracts under water at exact breakeven: insurance, not edge (it cut many small winners and saved a few
// large losers, and a handful of disasters made all of the difference).
// Both approved (2026-12-15: "yes 15 cooldown, yes to the breakeven exit"):
// 13. COOL-DOWN: a trade on an account traded by hand that closes at a loss (whole trade, flat to flat, from NinjaTrader's
//     own fills, before commissions) means no new trade on ANY account, any product, for CoolDownMinutes (15) from the fill
//     that closed it. Refused like rule 12: an order is cancelled once accepted, Buy / Sell Mkt from MicroTradeFlags is never
//     sent, and a new position from a hotkey or the DOM is closed at market. Closing a trade is always fine. Kept across
//     restarts; a loss that closed while the engine was off (a new build) counts too. Trades the engine made itself (an exit
//     that over-filled, a swap to the micro, a trim of an order the rules refused) don't count.
// 14. BREAKEVEN EXIT: an MES position of BreakEvenFromQty (2) or more under water gets one resting limit order named
//     "BreakEven" for the whole position at its breakeven (the average entry, rounded to the tick on the safe side). It
//     moves with every add, can be moved closer to the market, never further away or off (cancelled, it comes back), and
//     stays until the trade is closed even if the position shrinks. Every account gets its own (each one's average), like
//     the hard stop. When it fills, the trade's other working orders on that account go too, so a resting add or exit
//     can't open a new trade.
// The same day's profit-protection test on the trader's own trades: a breakeven stop or a trail from +5 or +10 points
// cut winners and lost money (t -2.2 to -2.7); a 10-point trail after +20 lost on single-entry trades. Only a breakeven
// stop from +30 held up (14 fires, all on trades with adds, half of them cutting a winner; t +0.98: insurance, not
// edge); the 12-15 trade would have closed near breakeven.
// Approved 2026-12-15: "yeah stop to breakeven after 30 points in profit".
// 15. STOP TO BREAKEVEN: once the price has been ProfitLockPoints (30) past a position's average entry, its hard stop goes
//     to breakeven (the average, rounded to the tick on the safe side) and stays there or closer for the rest of the trade:
//     it follows the average up with adds, never back. Any instrument, every account (each one's own average). A fill
//     there is an ordinary close, never a stop-out that ends the day. Adding in profit after it pulls the stop up to the new
//     average (1 @7000 + 4 @7030: stop 7024 for all 5).
// Rule 13 and breakeven (the trader, 2026-12-15: "close to breakeven is breakeven. it would have to be an actual loss to
// warrant the 15 minute hold time"): a trade closed within ScratchPoints (1 point) a contract of breakeven, however it was
// closed (by hand, the breakeven exit, a stop that slipped), is breakeven and starts no cool-down.

#region Using declarations
using System;
using System.Collections.Generic;
using System.Linq;
using NinjaTrader.Cbi;
#endregion

namespace NinjaTrader.NinjaScript.AddOns
{
	public static partial class CopyEngine
	{
		// ---- settings (persisted: hardStopPoints, secondContractRoom, stopDayAfterStop; MicroBackRoom is the room full size needs) ----
		public static double HardStopPoints = 15;			// ES points from the average entry; 0 = no hard stop
		public static double SecondContractRoom = 1800;		// room a second contract needs
		public static bool StopDayAfterStop = true;			// a stop-out ends the trading day for that account
		public static double BackstopSeconds = 2;			// price past the hard stop this long, position still open -> closed at market
		public static double StopReplaceSeconds = 2;		// a hard stop cancelled outside the engine comes back after this
		// v0.4.0 (persisted: dailyLossLimit, floorArm, allDone; looser values wait as pending.NAME = value@day)
		public static double DailyLossLimit = 750;			// rule 6: the most an account may lose in a trading day, open trade included; 0 = off
		public static double SmallDrawdown = 1000;			// v0.4.12: a firm drawdown this size or less (Tradeify 25K) makes a small account (SmallAccount)
		public static double FloorArmProfit = 750;			// rule 7: up this much over the start balance, the start balance is the floor; 0 = off
		public static bool AllDoneOnStop = true;			// rule 8: one account done for the day = every account done
		public static double LineFlatSlack = 20;			// flat with this little left before the line = the line is reached
		public static int LineSlipTicks = 1;				// a resting stop fills at its price or a tick past it (the 11/19 stops filled at their price)
		public const string DonePrefix = "done for today";
		public const string StopDayReason = "done for today: stopped out";
		public const string DllReason = "done for today: daily loss limit";
		public const string FloorReason = "done for today: start-balance floor";
		public const string BufferReason = "done for today: drawdown buffer line";	// v0.4.12: a small account's line above the firm's liquidation level

		private const string HardStopTag = "HardStop", TrimTag = "Trim";

		/// <summary>One open position's hard stop.</summary>
		private sealed class StopTrack
		{
			public int Side;							// +1 long, -1 short: the position this protects
			public double Tightest = double.NaN;		// the most protective price this position's stop has had; it never loosens
			public double Sent = double.NaN;			// the price the engine last sent or set
			public DateTime LastSubmit = DateTime.MinValue, LastChange = DateTime.MinValue, LastBackstop = DateTime.MinValue;
			public DateTime BeyondSince = DateTime.MinValue;	// since when the price has been past the stop
			public DateTime ForeignCancelAt = DateTime.MinValue;	// cancelled outside the engine (Close, Cancel all, by hand)
			public int Rejects;
			public double LinePrice = double.NaN;		// v0.4.0: the price the daily loss limit or the floor last set the stop to
			public string LineKind = "";				// "dll" or "floor": which one
			public string Line = "";					// the stop sits on that line now ("" = the 15 points, or the trader's own tighter stop)
			public double FullPrice = double.NaN;		// v0.4.7: the full hard stop, set when the position opens or grows (not on a reduction or a room change)
			public int FullQty;							// v0.4.7: the position size last seen (a bigger one sets FullPrice again)
			public double FullPoints = double.NaN;		// v0.4.7: HardStopPoints when FullPrice was set (a changed setting sets it again; tighter applies at once)
			public bool FullCapped;						// v0.4.9: a micro stop smaller than $750 (the account's room), or the narrow one (room unknown)
			public bool ProfitLocked;					// v0.4.19 rule 15: the price reached ProfitLockPoints past the average: the stop is at breakeven
		}
		private sealed class PosSnap { public int Signed; public double Avg; }

		private static readonly Dictionary<string, StopTrack> stopTracks = new Dictionary<string, StopTrack>(StringComparer.OrdinalIgnoreCase);	// acct|instrument
		private static readonly Dictionary<string, PosSnap> posSnaps = new Dictionary<string, PosSnap>(StringComparer.OrdinalIgnoreCase);		// acct|instrument: last position seen
		private static readonly Dictionary<string, KeyValuePair<int, DateTime>> stopFills = new Dictionary<string, KeyValuePair<int, DateTime>>(StringComparer.OrdinalIgnoreCase);	// acct|instrument: side the filled hard stop protected, when
		private static readonly Dictionary<string, double> stopAvg = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);	// acct|instrument: average entry of the trade the hard stop last protected (kept after it closes)
		private static readonly Dictionary<string, double> stopFull = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);	// v0.4.7 acct|instrument: that trade's FULL hard stop price (kept after it closes)
		private static readonly HashSet<string> stopCapped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);	// v0.4.9 acct|instrument: that trade's full stop was smaller than $750 (kept after it closes)
		private static readonly Dictionary<string, string> stopLine = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);	// acct|instrument: the line that stop sat on ("" = none), kept after it closes
		private static readonly HashSet<string> riskSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);		// accounts whose positions were recorded once (an open trade at start is not judged)
		private static readonly HashSet<string> riskCancelled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);	// acct|order id refused by the rules
		private static readonly List<KeyValuePair<Order, DateTime>> refusedMarket = new List<KeyValuePair<Order, DateTime>>();	// market orders refused (not copied)
		private static readonly List<KeyValuePair<Order, DateTime>> passedMarket = new List<KeyValuePair<Order, DateTime>>();	// market orders judged fine (not judged again)

		/// <summary>The same market order (NinjaTrader may hand out a new object once it has an id).</summary>
		private static bool SameMarket(Order a, Order b)
		{
			return ReferenceEquals(a, b) || (!string.IsNullOrEmpty(b.OrderId) && a.OrderId == b.OrderId && a.Account == b.Account);
		}
		private static readonly Dictionary<string, DateTime> lastTrim = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
		private static readonly Dictionary<string, DateTime> riskSaid = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

		/// <summary>v0.5.0 (the trader, 2026-12-15 19:20: "remove everything, all the
		/// rules"): from RulesOffFrom every one of the trader's own risk rules is off (rules 1-15: stops, the cool-down, both
		/// breakeven rules, add spacing, size caps, trading hours, micros only, the loss lines and every done-for-the-day).
		/// At once: the trader set aside the 12-10 next-day agreement ("do it now"). What stays: the copier,
		/// its safety (a liquidated follower sits out), the firm's own bookkeeping (passed, payout, consistency cap) and ONE
		/// rule of the trader's own, the $500 exit (DescaleTick).</summary>
		public static readonly DateTime RulesOffFrom = new DateTime(2026, 12, 15, 19, 0, 0);
		public static bool RulesOff { get { return DateTime.Now >= RulesOffFrom; } }
		private static bool RiskOn { get { return !CopySelfTest.Running && !RulesOff; } }

		// ================================================================ settings and chart calls
		// ---- v0.4.0 rule 9: a looser risk setting waits for the next trading day; tighter applies at once ----
		private static readonly string[] RiskKeys = { "hardStopPoints", "microBackRoom", "secondContractRoom", "stopDayAfterStop", "dailyLossLimit", "floorArm", "allDone" };
		private static readonly Dictionary<string, KeyValuePair<double, string>> pendingRisk = new Dictionary<string, KeyValuePair<double, string>>(StringComparer.OrdinalIgnoreCase);	// key -> (value, trading day it was asked on)

		private static double RiskGet(string k)
		{
			switch (k)
			{
				case "hardStopPoints": return HardStopPoints;
				case "microBackRoom": return MicroBackRoom;
				case "secondContractRoom": return SecondContractRoom;
				case "stopDayAfterStop": return StopDayAfterStop ? 1 : 0;
				case "dailyLossLimit": return DailyLossLimit;
				case "floorArm": return FloorArmProfit;
				case "allDone": return AllDoneOnStop ? 1 : 0;
				default: return double.NaN;
			}
		}

		private static void RiskSet(string k, double v)
		{
			switch (k)
			{
				case "hardStopPoints": HardStopPoints = v; break;
				case "microBackRoom": MicroBackRoom = v; break;
				case "secondContractRoom": SecondContractRoom = v; break;
				case "stopDayAfterStop": StopDayAfterStop = v != 0; break;
				case "dailyLossLimit": DailyLossLimit = v; break;
				case "floorArm": FloorArmProfit = v; break;
				case "allDone": AllDoneOnStop = v != 0; break;
			}
		}

		/// <summary>Is v looser than the rule in force? For the hard stop, the loss limit and the floor 0 (off) is the loosest
		/// and a bigger number is looser; for the room rules and the switches a smaller number (or off) is looser.</summary>
		private static bool RiskLooser(string k, double v)
		{
			double now = RiskGet(k);
			if (k == "hardStopPoints" || k == "dailyLossLimit" || k == "floorArm") return now > 0 && (v <= 0 || v > now);
			return v < now;
		}

		private static string RiskLabel(string k, double v)
		{
			switch (k)
			{
				case "hardStopPoints": return v > 0 ? "hard stop " + v.ToString("0.##") + " points" : "hard stop OFF";
				case "microBackRoom": return "ES needs " + v.ToString("N0") + " of room";
				case "secondContractRoom": return "2 contracts need " + v.ToString("N0") + " of room";
				case "stopDayAfterStop": return v != 0 ? "done for the day after a stop" : "keep trading after a stop";
				case "dailyLossLimit": return v > 0 ? "daily loss limit " + v.ToString("N0") : "daily loss limit OFF";
				case "floorArm": return v > 0 ? "start-balance floor once up " + v.ToString("N0") : "start-balance floor OFF";
				case "allDone": return v != 0 ? "one done = all done (per firm)" : "each account on its own after a stop";
				default: return k;
			}
		}

		/// <summary>Settings window: the risk rules. fullSizeRoom is MicroBackRoom (the room ES needs). Tighter or equal applies
		/// now; looser waits for the next trading day (rule 9). Returns what waits, one per line ("" = everything applied).</summary>
		public static string UpdateRiskSettings(double hardStopPoints, double fullSizeRoom, double secondContractRoom, bool stopDay, double dailyLoss, double floorArm, bool allDone)
		{
			lock (sync)
			{
				string today = DayKeyFor(DateTime.Now);
				double[] vals = { hardStopPoints, fullSizeRoom, secondContractRoom, stopDay ? 1 : 0, dailyLoss, floorArm, allDone ? 1 : 0 };
				var waits = new List<string>();
				for (int i = 0; i < RiskKeys.Length; i++)
				{
					string k = RiskKeys[i];
					double v = vals[i];
					if (RiskLooser(k, v))
					{
						// asked again for the same value: it keeps the day it was first asked on (saving the window twice does not push it back)
						KeyValuePair<double, string> old;
						string day = pendingRisk.TryGetValue(k, out old) && Math.Abs(old.Key - v) < 1e-9 ? old.Value : today;
						pendingRisk[k] = new KeyValuePair<double, string>(v, day);
						waits.Add(RiskLabel(k, v) + " (today: " + RiskLabel(k, RiskGet(k)) + ")");
					}
					else
					{
						pendingRisk.Remove(k);
						RiskSet(k, v);
					}
				}
				Log("settings: " + string.Join(", ", RiskKeys.Select(k => RiskLabel(k, RiskGet(k)))) + (waits.Count > 0 ? "; waiting for the next trading day: " + string.Join(", ", waits) : ""));
				SaveSettings();
				return string.Join("\n", waits);
			}
		}

		/// <summary>From the tick: looser values asked for on an earlier trading day take effect.</summary>
		private static void ApplyPendingRisk(DateTime now)
		{
			if (pendingRisk.Count == 0) return;
			string today = DayKeyFor(now);
			var due = pendingRisk.Where(kv => kv.Value.Value != today).ToList();
			if (due.Count == 0) return;
			foreach (var kv in due)
			{
				RiskSet(kv.Key, kv.Value.Key);
				pendingRisk.Remove(kv.Key);
				Log("settings: " + RiskLabel(kv.Key, kv.Value.Key) + " in force now (asked for on " + kv.Value.Value + ")");
			}
			SaveSettings();
		}

		/// <summary>Settings window: what a risk box shows (the value waiting for tomorrow, else the one in force).</summary>
		public static double RiskShown(string key)
		{
			lock (sync)
			{
				KeyValuePair<double, string> p;
				return pendingRisk.TryGetValue(key, out p) ? p.Key : RiskGet(key);
			}
		}

		/// <summary>Settings window: the looser values waiting for the next trading day, in plain words ("" = none).</summary>
		public static string PendingRiskText
		{
			get { lock (sync) return string.Join(", ", pendingRisk.Select(kv => RiskLabel(kv.Key, kv.Value.Key) + " (today: " + RiskLabel(kv.Key, RiskGet(kv.Key)) + ")")); }
		}

		/// <summary>Settings window, before a tighter daily loss limit is saved (it applies at once and can't be loosened until
		/// tomorrow): the accounts already down that much today, which it would close and end the day for right away.</summary>
		public static string AccountsPastLossLimit(double dailyLoss)
		{
			if (dailyLoss <= 0) return "";
			lock (sync)
				return string.Join(", ", infos.Values.Where(a => a.Connected && !double.IsNaN(a.DayStart) && a.StopDay != a.DayKey
					&& a.Value - a.ExitCost <= a.DayStart - dailyLoss + PassDollars + LineFlatSlack).Select(a => a.Name + " (down " + (a.DayStart - a.Value).ToString("N0") + ")"));
		}

		/// <summary>Is any account done for the day right now? Shadow and test mode can't be turned on then (rule 9).</summary>
		public static bool DoneToday { get { lock (sync) return AnyDoneToday(); } }

		private static bool AnyDoneToday()
		{
			return infos.Values.Any(a => a.Connected && a.StopDay.Length > 0 && a.StopDay == a.DayKey);
		}

		/// <summary>LoadSettings: the v0.4.0 numbers and the looser values waiting for tomorrow.</summary>
		private static void LoadRiskExtras()
		{
			string v;
			bool first = !settingsRaw.ContainsKey("dailyLossLimit");
			if (settingsRaw.TryGetValue("dailyLossLimit", out v) && !double.IsNaN(P(v)) && P(v) >= 0) DailyLossLimit = P(v);
			if (settingsRaw.TryGetValue("floorArm", out v) && !double.IsNaN(P(v)) && P(v) >= 0) FloorArmProfit = P(v);
			if (settingsRaw.TryGetValue("allDone", out v)) AllDoneOnStop = v != "0";
			pendingRisk.Clear();
			foreach (var kv in settingsRaw.Where(x => x.Key.StartsWith("pending.", StringComparison.OrdinalIgnoreCase)))
			{
				string k = RiskKeys.FirstOrDefault(x => string.Equals(x, kv.Key.Substring(8), StringComparison.OrdinalIgnoreCase));
				string[] parts = (kv.Value ?? "").Split('@');
				if (k != null && parts.Length == 2 && !double.IsNaN(P(parts[0])) && parts[1].Length > 0) pendingRisk[k] = new KeyValuePair<double, string>(P(parts[0]), parts[1]);
			}
			if (first)
				Log("risk rules v0.4.0: daily loss limit " + DailyLossLimit.ToString("N0") + ", start-balance floor once up " + FloorArmProfit.ToString("N0")
					+ ", one done = all done " + (AllDoneOnStop ? "on" : "off") + ", looser settings wait for the next trading day");
		}

		/// <summary>SaveSettings: the v0.4.0 numbers and the waiting values (pending.NAME = value@day).</summary>
		private static void SaveRiskExtras(Dictionary<string, string> d)
		{
			d["dailyLossLimit"] = F(DailyLossLimit);
			d["floorArm"] = F(FloorArmProfit);
			d["allDone"] = AllDoneOnStop ? "1" : "0";
			foreach (string k in d.Keys.Where(x => x.StartsWith("pending.", StringComparison.OrdinalIgnoreCase)).ToList()) d.Remove(k);
			foreach (var kv in pendingRisk) d["pending." + kv.Key] = F(kv.Value.Key) + "@" + kv.Value.Value;
		}

		/// <summary>For charts (MicroTradeFlags), before Buy Mkt / Sell Mkt goes out: "" = fine, else why not (plain words).</summary>
		public static string RiskCheck(string account, Instrument instr, bool buy, int qty)
		{
			// v0.4.1: a chart button never waits long on the engine (a UI thread stuck on the engine lock froze a chart on
			// 2026-11-18). Busy = a locked account still opens nothing (from the lock-free list of the last tick; an exit still
			// goes), anything else goes and the engine judges it when it arrives (refused copies, trims, locks).
			if (!System.Threading.Monitor.TryEnter(sync, 500))
			{
				Dictionary<string, Account> lk = lockedNow;
				Account la;
				if (account != null && instr != null && lk.TryGetValue(account, out la) && la != null)
				{
					Position p;
					lock (la.Positions) p = la.Positions.FirstOrDefault(x => x.MarketPosition != MarketPosition.Flat && x.Instrument.FullName == instr.FullName);
					bool exit = p != null && (buy ? p.MarketPosition == MarketPosition.Short : p.MarketPosition == MarketPosition.Long) && Math.Max(1, qty) <= p.Quantity;
					if (!exit) return "the account is locked for today, so nothing opens on it.";
				}
				Log("risk check before " + (buy ? "Buy" : "Sell") + " Mkt on " + account + " skipped: the engine was busy for 0.5 s (it judges the order when it arrives)");
				return "";
			}
			try
			{
				AccountInfo ai;
				if (!RiskOn || account == null || instr == null || !infos.TryGetValue(account, out ai) || !ai.Connected || ai.Account == null) return "";
				return EntryRefusal(ai, instr, buy, Math.Max(1, qty), double.NaN, null);
			}
			finally { System.Threading.Monitor.Exit(sync); }
		}

		/// <summary>The hard stop of an account's position, for display (NaN when none).</summary>
		public static double HardStopOf(string account, Instrument instr)
		{
			lock (sync)
			{
				StopTrack st;
				return account != null && instr != null && stopTracks.TryGetValue(account + "|" + instr.FullName, out st) ? st.Tightest : double.NaN;
			}
		}

		// ================================================================ helpers
		/// <summary>Traded by hand: the leader, a watched account, or any account while no leader is set. Rules 3 and 4 judge these.</summary>
		private static bool HandTraded(AccountInfo ai)
		{
			return ai.IsLeader || ai.Watch || Leader() == null;
		}

		/// <summary>Room for sizing: cash above the firm's minimum balance (an open trade's P&L left out). NaN = unknown.
		/// (2026-11-25: NOT the start-balance floor. The trader chose this after the simulation showed that measuring from the
		/// floor roughly doubled the time to pass or get paid, for 1.4% instead of 2.6% blown in 60 days.)</summary>
		private static double SizeRoom(AccountInfo ai)
		{
			return double.IsNaN(ai.MinBalance) ? double.NaN : ai.Cash - ai.MinBalance;
		}

		/// <summary>The room the room rule (ES or MES) uses: value above the firm's minimum (see SizeRoom).</summary>
		private static double RoomForSize(AccountInfo ai)
		{
			return ai.DrawdownRoom;
		}

		/// <summary>Kept for the room messages; the room is measured from the firm's level, so there is no floor note.</summary>
		private static string FloorNote(AccountInfo ai)
		{
			return "";
		}

		/// <summary>v0.4.0 rule 7, from Evaluate for accounts with a start balance: the floor switches on once the account is
		/// worth start + FloorArmProfit (an open trade counts); the first time this build sees an account, an end-of-day high
		/// that already got there counts too. Then the floor the room and size rules measure from.</summary>
		private static void UpdateRiskFloor(AccountInfo ai, double start)
		{
			double arm = FloorArmFor(ai);		// v0.4.12: 0 on a small account's evaluation
			// armed at another start balance (the rule row was changed, or guessed wrong at first): judged again from here
			if (ai.FloorArmed && (double.IsNaN(ai.FloorStart) || Math.Abs(ai.FloorStart - start) > 0.5))
			{
				Log(ai.Name + " start-balance floor off: it was set at a start of " + (double.IsNaN(ai.FloorStart) ? "?" : ai.FloorStart.ToString("N2")) + ", the rules now say " + start.ToString("N2"));
				ai.FloorArmed = false; ai.FloorStart = double.NaN;
				SaveState();
			}
			if (start > 0 && arm > 0 && !ai.FloorArmed)
			{
				string why = "";
				if (!ai.FloorKnown && !double.IsNaN(ai.EodHigh) && ai.EodHigh >= start + arm && ai.Value > start + PassDollars + LineFlatSlack)
					why = "it has closed a day at " + ai.EodHigh.ToString("N2");
				else if (!ai.PriceStale && ai.Value >= start + arm) why = "value " + ai.Value.ToString("N2");
				if (why.Length > 0)
				{
					ai.FloorArmed = true; ai.FloorStart = start;
					Log(ai.Name + " START-BALANCE FLOOR on: " + why + " (start " + start.ToString("N2") + " + " + arm.ToString("N0") + "); reaching " + start.ToString("N2") + " closes it and ends the day");
					// a firm minimum already at or over the start balance never comes back down: then the floor changes nothing (no card)
					if (double.IsNaN(ai.MinBalance) || ai.MinBalance < start)
						RaiseCard(CardSeverity.Info, ai.Name, "Floor on " + ShortName(ai.Name), "Up " + arm.ToString("N0") + " (" + why + "), so " + start.ToString("N0")
							+ " is this account's floor now: reaching it closes everything and ends the day.", false, "floor-on-" + ai.Name);
					SaveState();
				}
			}
			ai.FloorKnown = true;
			ai.PersonalFloor = ai.FloorArmed && arm > 0 && start > 0 ? start : double.NaN;
			ai.RiskFloor = double.IsNaN(ai.PersonalFloor) ? ai.MinBalance : double.IsNaN(ai.MinBalance) ? ai.PersonalFloor : Math.Max(ai.MinBalance, ai.PersonalFloor);
			ai.RiskRoom = double.IsNaN(ai.RiskFloor) ? double.NaN : ai.Value - ai.RiskFloor;
		}

		/// <summary>v0.4.12: an account whose firm drawdown is SmallDrawdown ($1,000) or less (Tradeify Select 25K). It trades
		/// MES only, always (GoMicroFlat); its MES position may lose SmallLoss ($800: all but DrawdownBuffer), which is its daily
		/// loss limit too (DailyLossFor); a line DrawdownBuffer above the firm's liquidation level pulls the stop closer when
		/// the room is less (RiskLevel); an evaluation has no start-balance floor (FloorArmFor).</summary>
		private static bool SmallAccount(AccountInfo ai)
		{
			return ai != null && ai.Rules != null && ai.Rules.MaxDrawdown > 0 && ai.Rules.MaxDrawdown <= SmallDrawdown;
		}

		/// <summary>v0.4.12: what a small account's MES position may lose, and its daily loss limit: the drawdown less the buffer.</summary>
		private static double SmallLoss(AccountInfo ai)
		{
			return ai == null || ai.Rules == null ? 0 : Math.Max(0, ai.Rules.MaxDrawdown - DrawdownBuffer);
		}

		/// <summary>v0.4.12: this account's daily loss limit (rule 6): DailyLossLimit, or SmallLoss on a small account.</summary>
		private static double DailyLossFor(AccountInfo ai)
		{
			return SmallAccount(ai) && SmallLoss(ai) > 0 ? SmallLoss(ai) : DailyLossLimit;
		}

		/// <summary>v0.4.12: the profit that switches the start-balance floor on (rule 7). None on a small account's evaluation
		/// (the trader, 2026-12-03: the firm's own trailing drawdown is the only floor, the whole $1,000 is room to scale in).</summary>
		private static double FloorArmFor(AccountInfo ai)
		{
			return SmallAccount(ai) && ai.Rules.ProfitTarget > 0 ? 0 : FloorArmProfit;
		}

		/// <summary>v0.4.0 rules 6 and 7: the dollar level the account may not go under after paying for its exits (the daily
		/// loss limit or the floor, whichever is higher). NegativeInfinity = neither applies.
		/// v0.4.12: a small account also keeps DrawdownBuffer ($200) above the firm's liquidation level (kind "buffer").</summary>
		private static double RiskLevel(AccountInfo ai, out string kind)
		{
			kind = "";
			double level = double.NegativeInfinity;
			double dll = DailyLossFor(ai);
			if (dll > 0 && !double.IsNaN(ai.DayStart)) { level = ai.DayStart - dll; kind = "dll"; }
			if (!double.IsNaN(ai.PersonalFloor) && ai.PersonalFloor > level) { level = ai.PersonalFloor; kind = "floor"; }
			if (SmallAccount(ai) && DrawdownBuffer > 0 && !double.IsNaN(ai.MinBalance) && ai.MinBalance + DrawdownBuffer > level)
			{ level = ai.MinBalance + DrawdownBuffer; kind = "buffer"; }
			return level;
		}

		/// <summary>v0.4.0: the price at which this position takes the account to its line (RiskLevel) after paying for its exit
		/// (a resting stop: LineSlipTicks + commission), rounded a tick toward safety. NaN = no line, or the account holds
		/// positions in other instruments too (the tick check closes those at market).</summary>
		private static double RiskLinePrice(AccountInfo ai, Position p, out string kind)
		{
			double level = RiskLevel(ai, out kind);
			if (double.IsNegativeInfinity(level) || ai.Account == null || p == null || p.Quantity <= 0 || !LineNumbersSane(ai)) { kind = ""; return double.NaN; }
			int others;
			lock (ai.Account.Positions) others = ai.Account.Positions.Count(x => x.MarketPosition != MarketPosition.Flat && x.Instrument.FullName != p.Instrument.FullName);
			MasterInstrument mi = p.Instrument.MasterInstrument;
			double perPoint = p.Quantity * mi.PointValue;
			if (others > 0 || perPoint <= 0) { kind = ""; return double.NaN; }
			double cash = ai.Account.Get(AccountItem.CashValue, Currency.UsDollar);		// fresh: a position event can come between ticks
			if (double.IsNaN(cash) || cash <= 0 || Math.Abs(cash - ai.Cash) > 2000) { kind = ""; return double.NaN; }	// a reconnect re-sync's odd number: the 15 points hold until the next tick
			double exit = p.Quantity * (LineSlipTicks * mi.TickSize * mi.PointValue + (IsMicro(p.Instrument) ? ExitCommissionMicro : ExitCommissionFull));
			double need = level + PassDollars + exit - cash;		// the open P&L the position may not go under
			bool longPos = p.MarketPosition == MarketPosition.Long;
			double raw = longPos ? p.AveragePrice + need / perPoint : p.AveragePrice - need / perPoint;
			double tick = mi.TickSize;
			if (tick <= 0) return raw;
			double n = raw / tick;
			return mi.RoundToTickSize((longPos ? Math.Ceiling(n - 1e-7) : Math.Floor(n + 1e-7)) * tick);
		}

		private static string LineName(string kind) { return kind == "floor" ? "start-balance floor" : kind == "buffer" ? "drawdown buffer line" : "daily loss limit"; }

		/// <summary>v0.4.0: the numbers the lines are built on can be trusted: connected and settled after (re)connecting, a cash
		/// value, a day start. Otherwise no line acts (the 15-point hard stop still does): a re-sync that reports odd cash for a
		/// moment must not close a trade or end everyone's day.</summary>
		private static bool LineNumbersSane(AccountInfo ai)
		{
			return ai.Connected && (DateTime.Now - ai.ConnectedSince).TotalSeconds >= ConnectStableSeconds
				&& !double.IsNaN(ai.Cash) && ai.Cash > 0 && !double.IsNaN(ai.Value) && !double.IsNaN(ai.DayStart) && ai.DayStart > 0;
		}

		/// <summary>Rule 4, the full-size contracts the room allows: 0 under MicroBackRoom, 1, or 2 with SecondContractRoom.</summary>
		private static int FullCap(AccountInfo ai)
		{
			double room = SizeRoom(ai);
			return double.IsNaN(room) ? 1 : room >= SecondContractRoom ? 2 : room >= MicroBackRoom ? 1 : 0;
		}

		/// <summary>Rule 4: contracts this account may hold in this instrument. 0 = no full size (under MicroBackRoom: micros only).
		/// v0.4.6 (2026-12-02, the trader trading MES for a while, "the same $750 stop like it is in the ES"): a micro is a
		/// tenth of its full size, so the room for 1 ES allows 10 MES (2 ES: 20 MES), and a full 15-point stop on 10 MES costs
		/// the same $750 as on 1 ES. Under MicroBackRoom it stays 1 micro. The other size of the same product already open
		/// counts against it: 1 ES held leaves only the 1 micro every account may hold; MES held take an ES per 10 (or part).</summary>
		private static int MaxContracts(AccountInfo ai, Instrument instr)
		{
			int full = FullCap(ai);
			if (instr == null) return full;
			int per = MicrosPer(instr);
			if (per <= 1) return full;		// no micro / full-size pair
			int other = OtherSizeHeld(ai, instr);
			// v0.4.9: micros may scale in to one full size's worth (10 MES) at any room; their one stop is $750 at most
			if (IsMicro(instr)) { int c = (full - other) * per; if (other == 0) c = Math.Max(c, per); return Math.Min(MaxMicros > 0 ? MaxMicros : int.MaxValue, Math.Max(1, c)); }		// v0.4.17 rule 11: at most MaxMicros
			return Math.Max(0, full - (other + per - 1) / per);
		}

		// micros that are not a tenth of their full size: BTC 5 coins / MBT 0.1, ETH 50 / MET 0.1, SI 5,000 oz / SIL 1,000
		private static readonly Dictionary<string, int> OddMicroRatio = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { { "MBT", 50 }, { "MET", 500 }, { "SIL", 5 } };

		/// <summary>v0.4.6: how many micros make one full-size contract of this product (10 for MES and ES). 1 = no micro pair.</summary>
		private static int MicrosPer(Instrument instr)
		{
			if (instr == null) return 1;
			string micro = MicroName(instr);
			if (micro == null) return 1;
			int odd;
			return OddMicroRatio.TryGetValue(micro, out odd) ? odd : 10;
		}

		/// <summary>v0.4.6: the micro's product name for an instrument of the pair (MES for ES and MES). null = no micro.</summary>
		private static string MicroName(Instrument instr)
		{
			if (IsMicro(instr)) return instr.MasterInstrument.Name;
			string m;
			return ConvertMap.TryGetValue(instr.MasterInstrument.Name, out m) ? m : null;
		}

		/// <summary>v0.4.6: contracts of the other size of the same product open on the account (for MES: the ES; for ES: the MES).</summary>
		private static int OtherSizeHeld(AccountInfo ai, Instrument instr)
		{
			if (ai.Account == null || instr == null) return 0;
			string fam = Family(instr);
			bool micro = IsMicro(instr);
			lock (ai.Account.Positions)
				return ai.Account.Positions.Where(x => x.MarketPosition != MarketPosition.Flat && Family(x.Instrument) == fam && IsMicro(x.Instrument) != micro).Sum(x => x.Quantity);
		}

		private static string CapWhy(AccountInfo ai, Instrument instr)
		{
			if (instr != null && IsMicro(instr) && MaxMicros > 0 && MaxContracts(ai, instr) >= MaxMicros)		// v0.4.17 rule 11
				return " (your limit: " + MaxMicros + " " + instr.MasterInstrument.Name + ")";
			double room = SizeRoom(ai);
			int per = MicrosPer(instr);
			string full = instr != null ? Family(instr) : "", micro = per > 1 ? MicroName(instr) : "";
			string one = per > 1 ? "1 " + full + " or " + per + " " + micro : "1 contract";
			string two = per > 1 ? "2 " + full + " or " + (2 * per) + " " + micro : "2";
			string held = "";
			if (per > 1)
			{
				int o = OtherSizeHeld(ai, instr);
				if (o > 0) held = "; the " + o + " " + (IsMicro(instr) ? full : micro) + " already open count" + (o == 1 ? "s" : "") + " too";
			}
			if (double.IsNaN(room)) return " (room unknown, so " + one + held + ")";
			return " (room " + room.ToString("N0") + ": " + one + " needs " + MicroBackRoom.ToString("N0") + ", " + two + " need " + SecondContractRoom.ToString("N0") + held + ")";
		}

		/// <summary>How far the hard stop sits from the average entry of this account's position of qty contracts, in the
		/// instrument's price. Full size: HardStopPoints on ES, elsewhere the same dollars per contract ($750 at 15).
		/// v0.4.7 (2026-12-02, the trader: "the same $750 stop like it is in the ES"): on an account with at least
		/// MicroBackRoom ($1,000) of room, a micro position's stop is one full-size stop in dollars for the whole position:
		/// 1 MES = 150 points, 5 MES = 30, 10 MES or more the full size's 15 (never closer). Under that room, or with the room
		/// unknown, it stays the full size's 15 points ($75 a MES), so one loss can't finish an account (the trader chose this
		/// over a $750 stop capped by the room, which would leave a low-room account with nothing after one loss).</summary>
		private static double HardStopDistance(AccountInfo ai, Instrument instr, int qty)
		{
			double full;
			if (Family(instr) == "ES") full = HardStopPoints;
			else
			{
				double pv = instr.MasterInstrument.PointValue, fullPv = pv;
				if (IsMicro(instr))
				{
					Instrument f = FullInstrumentFor(instr);
					fullPv = f != null ? f.MasterInstrument.PointValue : pv * 10;
				}
				full = fullPv > 0 ? HardStopPoints * 50.0 / fullPv : HardStopPoints;
			}
			if (!IsMicro(instr) || qty <= 0) return full;
			// v0.4.9: $750 for the whole micro position on every account (less only when the account can't lose that much)
			bool capped;
			double dollars = MicroStopDollars(ai, out capped);
			double mpv = instr.MasterInstrument.PointValue;
			if (double.IsNaN(dollars) || mpv <= 0) return full;		// unknown or not trusted (a reconnect's odd cash): the narrow stop
			return Math.Max(4 * instr.MasterInstrument.TickSize, dollars / (mpv * qty));
		}

		/// <summary>v0.4.9: what a micro position may lose at its hard stop, the whole position together: one full-size stop
		/// (HardStopPoints on ES = $750), or less when the account can't lose that much before the drawdown buffer (cash above
		/// the firm's minimum, less DrawdownBuffer). capped = less than $750, or unknown (NaN: room unknown or not trusted).</summary>
		private static double MicroStopDollars(AccountInfo ai, out bool capped)
		{
			// v0.4.10 (the trader, 2026-12-03 09:08: "when i'm this low do not stop me out, blow the account when i'm this low
			// and i'm in the mes"): $750 on every account whatever its room; an account that can't lose that much is ended by
			// the firm's own liquidation, never stopped sooner by the engine
			capped = false;
			// v0.4.12: a small account (Tradeify 25K) may lose all but DrawdownBuffer of its drawdown ($800); the buffer line
			// (RiskLevel) pulls the resting stop closer when the room is less
			if (SmallAccount(ai) && SmallLoss(ai) > 0) return SmallLoss(ai);
			return HardStopPoints * 50.0;
		}

		/// <summary>v0.4.9: does this account's stop-out end the day for its whole firm (rule 8)? A trade of the trader's own
		/// (leader, watched, or no leader): always. A follower's: only at a full $750 stop; a follower with less room is stopped
		/// sooner by its own smaller stop, and that ends only its own day (2026-12-03 08:55).</summary>
		private static bool AllDoneFor(AccountInfo ai, string key)
		{
			return HandTraded(ai) || !stopCapped.Contains(key);
		}

		/// <summary>The hard stop for a position: the distance from its average entry, rounded to a tick toward the entry (never further).</summary>
		private static double HardStopPrice(AccountInfo ai, Position p)
		{
			// v0.4.17 rule 10: an MES position's one stop is MicroStopPoints from its FIRST entry, whatever was added since
			int side = p.MarketPosition == MarketPosition.Long ? 1 : -1;
			if (IsMicro(p.Instrument) && MicroStopPoints > 0)
				return StopPriceAt(p.Instrument.MasterInstrument, side, FirstEntry(ai.Name + "|" + p.Instrument.FullName, side, p.AveragePrice), MicroStopPoints);
			return StopPriceAt(p.Instrument.MasterInstrument, p.MarketPosition == MarketPosition.Long ? 1 : -1, p.AveragePrice, HardStopDistance(ai, p.Instrument, p.Quantity));
		}

		/// <summary>v0.4.7: the price d from avg on the losing side of a position (side +1 long, -1 short), rounded a tick toward
		/// the entry (never further).</summary>
		private static double StopPriceAt(MasterInstrument mi, int side, double avg, double d)
		{
			double tick = mi.TickSize;
			double raw = side > 0 ? avg - d : avg + d;
			if (tick <= 0) return raw;
			double n = raw / tick;
			double r = (side > 0 ? Math.Ceiling(n - 1e-7) : Math.Floor(n + 1e-7)) * tick;
			return mi.RoundToTickSize(r);
		}

		/// <summary>v0.3.3: did a trade close at the FULL hard stop (its full distance from the average entry, or worse)? side =
		/// the position's side (+1 long, -1 short). Only that is a stop-out that ends the day: a stop the trader moved closer that
		/// fills is an ordinary loss (2026-11-25: a short whose stop the trader had moved in to 4.25 points
		/// locked the account; the trader's rule is "15 points total"). The daily loss limit and the floor end the day on
		/// their own lines (LineHit).
		/// v0.4.7: judged against fullPrice, the full stop's own rounded price as ManageHardStop last set it for that position
		/// (stopFull). A micro's full distance depends on the size and the room, and comparing points missed a fill right at
		/// the stop whenever the rounding took more than half a tick (7 or 9 MES, or an average between ticks). NaN = not
		/// known: the full stop (the safe side).</summary>
		private static bool FullHardStop(Instrument instr, int side, double exitPrice, double fullPrice)
		{
			if (HardStopPoints <= 0 || exitPrice <= 0) return false;
			if (double.IsNaN(fullPrice)) return true;
			double tol = instr.MasterInstrument.TickSize / 2;
			return side > 0 ? exitPrice <= fullPrice + tol : exitPrice >= fullPrice - tol;
		}

		/// <summary>The newest last price the engine has for an instrument (a chart's, or its own feed). NaN = none.</summary>
		private static double RiskLast(Instrument i)
		{
			double last = double.NaN;
			DateTime t = DateTime.MinValue;
			NinjaTrader.Data.MarketData md = i.MarketData;
			if (md != null && md.Last != null && md.Last.Price > 0) { last = md.Last.Price; t = md.Last.Time; }
			DateTime ft;
			double fp = FeedLast(i, out ft);
			if (!double.IsNaN(fp) && fp > 0 && (double.IsNaN(last) || ft > t)) last = fp;
			if (double.IsNaN(last)) EnsurePrices(i);
			return last;
		}

		private static string Px(double v) { return v.ToString("0.00##"); }

		/// <summary>A log line at most once a minute per key (a refusal reconciliation meets every few seconds).</summary>
		private static void RiskSay(string key, string line)
		{
			DateTime last;
			if (riskSaid.TryGetValue(key, out last) && (DateTime.Now - last).TotalSeconds < 60) return;
			riskSaid[key] = DateTime.Now;
			Log(line);
		}

		// ================================================================ rules 3 and 4: is a new order allowed?
		/// <summary>"" = allowed, else why not (plain words). price = where it would fill (NaN = market: the last price).
		/// self = the order itself when it already exists (it is not counted twice, and only orders placed before it count).</summary>
		private static string EntryRefusal(AccountInfo ai, Instrument instr, bool buy, int qty, double price, Order self)
		{
			if (qty <= 0 || ai.Account == null || instr == null) return "";
			Position p = PositionOf(ai.Account, instr);
			int held = SignedQty(p), dir = buy ? 1 : -1;
			int opening = held != 0 && Math.Sign(held) != dir ? qty - Math.Abs(held) : qty;
			if (opening <= 0) return "";		// an exit: always allowed
			if (ai.IsLocked) return "the account is locked (" + ai.LockReason + "), so nothing opens on it.";
			string name = instr.MasterInstrument.Name;
			bool adding = held != 0 && Math.Sign(held) == dir;
			// v0.4.17 rule 12: no new ES/MES trade in the closed hours (adds and exits are fine)
			if (!adding && Family(instr) == "ES")
			{
				string hours = EntryHoursRefusal(DateTime.Now);
				if (hours.Length > 0) return hours;
			}
			if (!adding)		// v0.4.19 rule 13: no new trade in the cool-down after a loss (any product)
			{
				string cool = CoolDownRefusal(DateTime.Now, true);
				if (cool.Length > 0) return cool;
			}
			if (adding && IsMicro(instr))
			{
				// v0.4.9: scaling in on a micro is allowed, against the trade too (the trader, 2026-12-03: "in the micros i need to
				// be able to scale in"). v0.4.17: the whole position keeps one stop, MicroStopPoints from the FIRST entry; an add at
				// or past it is refused.
				double px = double.IsNaN(price) || price <= 0 ? RiskLast(instr) : price;
				if (!double.IsNaN(px) && !NoMicroStopsToday())		// v0.4.10: no MES stop today, so nothing to put past the price
				{
					double stop = StopPriceAt(instr.MasterInstrument, dir, FirstEntry(ai.Name + "|" + instr.FullName, dir, p.AveragePrice), MicroStopPoints);
					double last = RiskLast(instr), worst = px;
					if (!double.IsNaN(last)) worst = dir > 0 ? Math.Min(px, last) : Math.Max(px, last);
					double tick = instr.MasterInstrument.TickSize;
					if (dir > 0 ? stop >= worst - tick : stop <= worst + tick)
						return "this trade's " + name + " stop is at " + Px(stop) + " (" + MicroStopPoints.ToString("0.##") + " points from your first entry) and this add is at " + Px(worst) + ". Nothing adds at or past the stop.";
				}
				// v0.4.15: the spacing rule (ScaleInSpacing from the furthest fill, and from the trader's other adds working before this one)
				List<double> restingAdds;
				lock (ai.Account.Orders)
					restingAdds = ai.Account.Orders.Where(x => IsWorking(x) && !ReferenceEquals(x, self) && x.Instrument.FullName == instr.FullName && IsBuy(x.OrderAction) == buy
						&& !IsEngineOrder(x) && !riskCancelled.Contains(OrderKey(x))
						&& (self == null || ((string.IsNullOrEmpty(self.OrderId) || x.OrderId != self.OrderId) && x.Time <= self.Time)))
						.Select(OrderLevel).ToList();
				string spacing = SpacingRefusal(instr, dir, p.AveragePrice, px, ScaleFrom(ai.Name + "|" + instr.FullName, p.AveragePrice), restingAdds, 0);
				if (spacing.Length > 0) return spacing;
			}
			else if (adding)
			{
				double px = double.IsNaN(price) || price <= 0 ? RiskLast(instr) : price;
				double tol = instr.MasterInstrument.TickSize / 2;
				if (!double.IsNaN(px) && (dir > 0 ? px < p.AveragePrice - tol : px > p.AveragePrice + tol))
					return "it adds to a losing trade (" + (dir > 0 ? "long " : "short ") + Math.Abs(held) + " " + name + " from " + Px(p.AveragePrice) + ", this "
						+ (buy ? "buys at " : "sells at ") + Px(px) + "). Never add to a loser.";
			}
			int same = adding ? Math.Abs(held) : 0;
			int others = 0;
			if (held == 0 || adding)
			{
				lock (ai.Account.Orders)
					others = ai.Account.Orders.Where(x => IsWorking(x) && !ReferenceEquals(x, self) && x.Instrument.FullName == instr.FullName && IsBuy(x.OrderAction) == buy
						&& !IsEngineOrder(x) && !riskCancelled.Contains(OrderKey(x))
						&& (self == null || ((string.IsNullOrEmpty(self.OrderId) || x.OrderId != self.OrderId) && x.Time <= self.Time && (string.IsNullOrEmpty(self.Oco) || x.Oco != self.Oco))))
						.Sum(x => x.Quantity - x.Filled);
			}
			int cap = MaxContracts(ai, instr);
			if (same + others + opening <= cap) return "";
			if (cap == 0 && FullCap(ai) == 0)
				return name + " needs " + MicroBackRoom.ToString("N0") + " of room and this account has " + SizeRoom(ai).ToString("N0") + ". Trade the micro.";
			return "it would make " + (same + others + opening) + " " + name + (others > 0 ? " (counting your other working orders)" : "") + ", and the most right now is " + cap + CapWhy(ai, instr) + ".";
		}

		/// <summary>Cancel an order the rules refuse, once, with a card that says why.</summary>
		private static void RefuseOrder(AccountInfo ai, Order o, string why)
		{
			if (!riskCancelled.Add(OrderKey(o))) return;
			string what = o.OrderAction + " " + (o.Quantity - o.Filled) + " " + o.Instrument.FullName + " " + o.OrderType
				+ (o.LimitPrice > 0 ? " limit " + Px(o.LimitPrice) : "") + (o.StopPrice > 0 ? " stop " + Px(o.StopPrice) : "");
			Log(ai.Name + " order REFUSED by the risk rules: " + what + ": " + why);
			if (ai.IsLeader) leaderLastEvent = DateTime.Now;
			CancelOrders(ai, new List<Order> { o }, "risk rules");
			RaiseCard(CardSeverity.Warning, ai.Name, "Order cancelled " + ShortName(ai.Name), what + " was cancelled: " + why + ShadowNote(), false, "risk-" + ai.Name);
		}

		// ================================================================ order and position events
		/// <summary>Called first for every order event (after the chase). The hard stop's and trim's own events are handled
		/// here, and on accounts traded by hand a new order is judged by rules 3 and 4. True = handled; nothing else looks at
		/// it (a refused order is never copied).</summary>
		private static bool RiskOrderEvent(OrderEventArgs e, Order o, AccountInfo ai)
		{
			if (o.Name == HardStopTag) { if (RiskOn) HardStopEvent(e, o, ai); return true; }
			if (o.Name == TrimTag) { TrimEvent(e, o, ai); return true; }
			if (o.Name == BreakEvenTag) { if (RiskOn) BreakEvenEvent(e, o, ai); return true; }		// v0.4.19 rule 14
			if (o.Name == DescaleTag) { DescaleEvent(e, o, ai); return true; }		// v0.5.0: the $500 exit
			if (!RiskOn || IsEngineOrder(o) || !HandTraded(ai)) return false;
			string key = OrderKey(o);
			if (conversions.ContainsKey(key)) return false;
			if (SelfConverts(ai) && !IsMicro(o.Instrument)) return false;		// becomes the micro first; the micro order is judged
			DateTime now = DateTime.Now;
			if (o.OrderType == OrderType.Market)
			{
				refusedMarket.RemoveAll(kv => (now - kv.Value).TotalSeconds > 120);
				passedMarket.RemoveAll(kv => (now - kv.Value).TotalSeconds > 120);
				if (refusedMarket.Any(kv => SameMarket(kv.Key, o))) return true;
				if (passedMarket.Any(kv => SameMarket(kv.Key, o))) return false;		// judged once, at its first event
				// judged before it fills (a market order shows up as Initialized / Submitted first); a fill seen first is left to the trim
				if (e.OrderState == OrderState.Filled || e.OrderState == OrderState.PartFilled || e.OrderState == OrderState.Cancelled || e.OrderState == OrderState.Rejected) return false;
				string why = EntryRefusal(ai, o.Instrument, IsBuy(o.OrderAction), o.Quantity, double.NaN, o);
				if (why.Length == 0) { passedMarket.Add(new KeyValuePair<Order, DateTime>(o, now)); return false; }
				refusedMarket.Add(new KeyValuePair<Order, DateTime>(o, now));
				Log(ai.Name + " market order against the risk rules (" + o.OrderAction + " " + o.Quantity + " " + o.Instrument.FullName + "): " + why + " Not copied; what it adds is closed once it fills.");
				RaiseCard(CardSeverity.Warning, ai.Name, "Order against your rules " + ShortName(ai.Name), o.OrderAction + " " + o.Quantity + " " + o.Instrument.FullName + " at market: " + why
					+ " A market order can't be stopped once it is sent, so what it adds is closed at market when it fills." + ShadowNote(), false, "risk-" + ai.Name);
				return true;
			}
			if (e.OrderState != OrderState.Accepted && e.OrderState != OrderState.Working) return false;
			if (string.IsNullOrEmpty(o.OrderId)) return false;
			if (riskCancelled.Contains(key)) return true;
			double price = o.OrderType == OrderType.Limit || o.OrderType == OrderType.StopLimit ? o.LimitPrice : o.StopPrice;
			string w = EntryRefusal(ai, o.Instrument, IsBuy(o.OrderAction), o.Quantity - o.Filled, price, o);
			if (w.Length == 0) return false;
			RefuseOrder(ai, o, w);
			return true;
		}

		private static void HardStopEvent(OrderEventArgs e, Order o, AccountInfo ai)
		{
			string tk = ai.Name + "|" + o.Instrument.FullName;
			StopTrack st;
			stopTracks.TryGetValue(tk, out st);
			DateTime now = DateTime.Now;
			if (e.OrderState == OrderState.Filled)
			{
				string what = o.OrderAction + " " + o.Filled + " " + o.Instrument.FullName + " at " + Px(o.AverageFillPrice) + " (stop " + Px(o.StopPrice) + ")";
				stopFills[tk] = new KeyValuePair<int, DateTime>(IsBuy(o.OrderAction) ? -1 : 1, now);
				if (ai.IsLeader) leaderLastEvent = now;
				// v0.4.0: a stop sitting on the daily loss limit or the floor ends the day whatever the trade made
				string line;
				if (stopLine.TryGetValue(tk, out line) && line.Length > 0)
				{
					Log(ai.Name + " HARD STOP filled on the " + LineName(line) + ": " + what);
					LineHit(ai, line, "the stop on the " + LineName(line) + " closed the trade: " + what);
					return;
				}
				// v0.3.3: only the FULL hard stop ends the day. A stop the trader moved closer (or trailed to the entry or past it)
				// closed an ordinary trade: no stop-out. Entry unknown = the full stop (the safe side).
				double avg, fullPx;
				int posSide = IsBuy(o.OrderAction) ? -1 : 1;		// a buy closes a short
				bool known = stopAvg.TryGetValue(tk, out avg) && avg > 0;
				if (!stopFull.TryGetValue(tk, out fullPx)) fullPx = double.NaN;
				bool full = !known || FullHardStop(o.Instrument, posSide, o.AverageFillPrice, fullPx);
				double pts = known ? (posSide > 0 ? avg - o.AverageFillPrice : o.AverageFillPrice - avg) : double.NaN;
				Log(ai.Name + " HARD STOP filled: " + what + (full ? "" : " from " + Px(avg) + ": " + (pts > 0 ? "a " + pts.ToString("0.##") + "-point loss" : "at or past the entry")
					+ ", closer than the full stop at " + Px(fullPx) + ": no stop-out"));
				if (full && IsMicro(o.Instrument)) MicroStopped(ai, "The MES stop closed the trade: " + what);		// v0.4.17 rule 10: no lock
				else if (full) StopOut(ai, "The hard stop closed the trade: " + what, AllDoneFor(ai, tk));
			}
			else if (e.OrderState == OrderState.Rejected)
			{
				if (st != null) st.Rejects++;
				int n = st != null ? st.Rejects : 1;
				string why = ((e.Comment ?? "").Trim() + (e.Error != ErrorCode.NoError ? " [" + e.Error + "]" : "")).Trim();
				Log(ai.Name + " hard stop REJECTED " + o.Instrument.FullName + " stop " + Px(o.StopPrice) + (why.Length > 0 ? ": " + why : "") + " (" + n + ")");
				RaiseCard(n >= 3 ? CardSeverity.Critical : CardSeverity.Warning, ai.Name, "Hard stop rejected " + ShortName(ai.Name),
					"The broker refused the hard stop at " + Px(o.StopPrice) + (why.Length > 0 ? " (" + why + ")" : "") + ". The engine keeps trying, and closes the trade at market if the price gets there.", n >= 3, "hs-reject-" + ai.Name);
			}
			else if (e.OrderState == OrderState.Cancelled)
			{
				if (ourCancels.Remove(OrderKey(o))) return;
				if (st != null) st.ForeignCancelAt = now;
				Log(ai.Name + " hard stop " + o.Instrument.FullName + " cancelled outside the engine; it comes back in " + StopReplaceSeconds + " s if the trade is still open");
			}
			else if (e.OrderState == OrderState.Accepted || e.OrderState == OrderState.Working)
			{
				if (st != null) { st.Rejects = 0; ClearCard("hs-reject-" + ai.Name); }
				// a move by the trader is judged at once (further = put back, closer = kept)
				Position p = PositionOf(ai.Account, o.Instrument);
				if (p != null)
				{
					List<Order> w;
					lock (ai.Account.Orders) w = ai.Account.Orders.Where(IsWorking).ToList();
					ManageHardStop(ai, p, w, now);
				}
			}
		}

		private static void TrimEvent(OrderEventArgs e, Order o, AccountInfo ai)
		{
			if (e.OrderState == OrderState.Rejected)
			{
				string why = ((e.Comment ?? "").Trim() + (e.Error != ErrorCode.NoError ? " [" + e.Error + "]" : "")).Trim();
				Log(ai.Name + " trim REJECTED " + o.OrderAction + " " + o.Quantity + " " + o.Instrument.FullName + (why.Length > 0 ? ": " + why : "") + "; the next try waits a minute");
				lastTrim[ai.Name + "|" + o.Instrument.FullName] = DateTime.Now.AddSeconds(60);		// not every 3 s at a broker that refuses
				RaiseCard(CardSeverity.Critical, ai.Name, "Trim rejected " + ShortName(ai.Name), "The engine could not close the extra " + o.Quantity + " " + o.Instrument.FullName
					+ (why.Length > 0 ? " (" + why + ")" : "") + ". Close it by hand.", true, "trimfail-" + ai.Name);
			}
			else if (e.OrderState == OrderState.Filled)
				Log(ai.Name + " trim filled: " + o.OrderAction + " " + o.Filled + " " + o.Instrument.FullName + " at " + Px(o.AverageFillPrice));
		}

		/// <summary>From HandlePositionEvent: a flat instrument loses its hard stop at once; a new or changed position is judged
		/// (rules 3 and 4 on accounts traded by hand) and gets its hard stop now rather than at the next tick.</summary>
		private static void RiskPositionEvent(AccountInfo ai, PositionEventArgs e)
		{
			if (!RiskOn || ai.Account == null) return;
			Instrument instr = e.Position.Instrument;
			string key = ai.Name + "|" + instr.FullName;
			DateTime now = DateTime.Now;
			List<Order> working;
			lock (ai.Account.Orders) working = ai.Account.Orders.Where(IsWorking).ToList();
			if (e.MarketPosition == MarketPosition.Flat)
			{
				List<Order> hs = working.Where(o => o.Name == HardStopTag && o.Instrument.FullName == instr.FullName).ToList();
				if (hs.Count > 0) CancelOrders(ai, hs, "hard stop: the trade is closed");
				stopTracks.Remove(key);
				if (riskSeen.Contains(ai.Name)) posSnaps[key] = new PosSnap();
				SetScaleFrom(key, double.NaN);		// v0.4.15
				ForgetFirstEntry(key);		// v0.4.17
				// v0.4.19 rule 14: the breakeven exit goes with the trade; after it filled, so do the trade's other orders (a resting
				// add or exit would open a new trade)
				List<Order> bes = working.Where(o => o.Name == BreakEvenTag && o.Instrument.FullName == instr.FullName).ToList();
				KeyValuePair<int, DateTime> bef;
				if (beFills.TryGetValue(key, out bef) && (now - bef.Value).TotalSeconds < 5)
					bes.AddRange(working.Where(o => o.Instrument.FullName == instr.FullName && !IsEngineOrder(o)));
				if (bes.Count > 0) CancelOrders(ai, bes, "breakeven exit: the trade is closed");
				beTracks.Remove(key);
				SetBeArmed(key, 0);
				return;
			}
			Position p = PositionOf(ai.Account, instr);
			if (p == null) return;
			// a hard stop that filled a moment ago and turned the position around (it raced the trader's own stop): closed at once
			KeyValuePair<int, DateTime> sf;
			if (stopFills.TryGetValue(key, out sf) && (now - sf.Value).TotalSeconds < 5 && SignedQty(p) * sf.Key < 0)
			{
				stopFills.Remove(key);
				ai.SuppressUntil = now.AddSeconds(5);		// this close covers it: no trim, no lock close on top
				string what = (p.MarketPosition == MarketPosition.Long ? "long " : "short ") + p.Quantity + " " + instr.FullName;
				Log(ai.Name + (ShadowMode ? " SHADOW would close " : " <- close ") + what + ": opened by the hard stop filling after the trade was already closed");
				if (!ShadowMode)
				{
					try { ai.Account.Flatten(new[] { instr }); }
					catch (Exception ex) { Log(ai.Name + " close FAILED: " + ex.Message); }
				}
				RaiseCard(CardSeverity.Critical, ai.Name, "Extra position closed " + ShortName(ai.Name), "The hard stop filled after the trade was already closed (your own stop got there first), which opened "
					+ what + ". It was closed at market." + ShadowNote(), false, "hs-reverse-" + ai.Name);
				return;
			}
			// v0.4.19: the same for the breakeven exit filling after the trade was closed another way
			KeyValuePair<int, DateTime> bf;
			if (beFills.TryGetValue(key, out bf) && (now - bf.Value).TotalSeconds < 5 && SignedQty(p) * bf.Key < 0)
			{
				beFills.Remove(key);
				ai.SuppressUntil = now.AddSeconds(5);
				string what = (p.MarketPosition == MarketPosition.Long ? "long " : "short ") + p.Quantity + " " + instr.FullName;
				Log(ai.Name + (ShadowMode ? " SHADOW would close " : " <- close ") + what + ": opened by the breakeven exit filling after the trade was already closed");
				if (!ShadowMode)
				{
					try { ai.Account.Flatten(new[] { instr }); }
					catch (Exception ex) { Log(ai.Name + " close FAILED: " + ex.Message); }
				}
				RaiseCard(CardSeverity.Critical, ai.Name, "Extra position closed " + ShortName(ai.Name), "The breakeven exit filled after the trade was already closed, which opened "
					+ what + ". It was closed at market." + ShadowNote(), false, "be-reverse-" + ai.Name);
				return;
			}
			if (riskSeen.Contains(ai.Name) && HandTraded(ai)) CheckGrowth(ai, p, now);
			ManageHardStop(ai, p, working, now);
			try { ManageBreakEven(ai, p, working, now); }		// v0.4.19 rule 14
			catch (Exception ex) { Log(ai.Name + " breakeven exit error: " + ex.Message); }
		}

		// ================================================================ the tick (after Evaluate, under the lock)
		// v0.4.9 ONE TIME (the trader, 2026-12-03 ~08:58: "Unlock today"): at 08:55 four followers' 15-point MES stops (the rule
		// this build replaces) ended the day for every account and closed the leader's trade, whose own stop was 150 points
		// away. Today's done-for-the-day locks are lifted once (state key oneTimeUnlock); a stop-out later today locks as usual.
		private const string OneTimeUnlockDay = "2026-12-03";
		private static bool oneTimeUnlockDone;
		private static void OneTimeUnlock(DateTime now)
		{
			if (oneTimeUnlockDone || (now - engineStart).TotalSeconds < 10) return;		// every account seen first
			oneTimeUnlockDone = true;
			string v;
			if (stateRaw.TryGetValue("oneTimeUnlock", out v) && v == OneTimeUnlockDay) return;
			stateRaw["oneTimeUnlock"] = OneTimeUnlockDay;
			if (DayKeyFor(now) != OneTimeUnlockDay) { SaveState(); return; }
			var names = new List<string>();
			foreach (string firm in allDoneByFirm.Where(kv => kv.Value.Key == OneTimeUnlockDay).Select(kv => kv.Key).ToList())
			{
				allDoneByFirm.Remove(firm);
				foreach (Card c in cards.Where(c => c.Key == "alldone-" + firm && !c.Acked)) c.Acked = true;
				ClearCard("alldone-" + firm);
			}
			foreach (AccountInfo ai in infos.Values.Where(a => a.StopDay == OneTimeUnlockDay))
			{
				if (ai.LockReason == ai.StopDayWhy || (ai.LockReason ?? "").StartsWith(DonePrefix, StringComparison.Ordinal)) ai.LockReason = "";
				ai.StopDay = ""; ai.StopDayWhy = "";
				foreach (Card c in cards.Where(c => (c.Key == "stopday-" + ai.Name || c.Key == "relock-" + ai.Name) && !c.Acked)) c.Acked = true;
				ClearCard("stopday-" + ai.Name); ClearCard("relock-" + ai.Name);
				names.Add(ai.Name);
			}
			// accounts not on the roster right now: their saved rows
			foreach (string k in stateRaw.Keys.Where(x => x.EndsWith(".stopDay", StringComparison.OrdinalIgnoreCase)).ToList())
			{
				if (stateRaw[k] != OneTimeUnlockDay) continue;
				string pre = k.Substring(0, k.Length - "stopDay".Length);
				stateRaw[k] = ""; stateRaw[pre + "stopDayWhy"] = "";
				string lr;
				if (stateRaw.TryGetValue(pre + "lockReason", out lr) && (lr ?? "").StartsWith(DonePrefix, StringComparison.Ordinal)) stateRaw[pre + "lockReason"] = "";
			}
			Log("ONE-TIME UNLOCK for " + OneTimeUnlockDay + " (asked for by the trader after the 08:55 follower stops): " + (names.Count > 0 ? string.Join(", ", names) : "no account") + " can trade again");
			RaiseCard(CardSeverity.Info, "", "Unlocked for today", "Today's done-for-the-day locks from the 08:55 follower stops are lifted. Your hard stops, the daily loss limit and the floor still apply, and a stop-out locks as usual.", false, "unlock-" + OneTimeUnlockDay);
			SaveState();
		}

		private static void RiskTick(AccountInfo ai, DateTime now)
		{
			OneTimeUnlock(now);		// v0.4.9
			// v0.5.0: all rules off: what the old rules left behind goes, and the $500 exit is the only rule
			if (RulesOff && !CopySelfTest.Running && ai.Connected && ai.Account != null && !ai.Excluded)
			{
				try { RulesOffCleanup(ai, now); } catch (Exception ex) { Log(ai.Name + " rules-off cleanup error: " + ex.Message); }
				try { DescaleTick(ai, now); } catch (Exception ex) { Log(ai.Name + " $" + DescaleDollars.ToString("N0") + " exit check error: " + ex.Message); }
				try { TrailFloorTick(ai, now); } catch (Exception ex) { Log(ai.Name + " floor check error: " + ex.Message); }
				return;
			}
			if (!RiskOn || !ai.Connected || ai.Account == null || ai.Excluded) return;
			CoolDownScan(now);		// v0.4.19 rule 13 (every account traded by hand; at most once per 0.2 s)
			List<Position> positions;
			List<Order> working;
			lock (ai.Account.Positions) positions = ai.Account.Positions.Where(p => p.MarketPosition != MarketPosition.Flat).ToList();
			lock (ai.Account.Orders) working = ai.Account.Orders.Where(IsWorking).ToList();
			bool hand = HandTraded(ai);
			string prefix = ai.Name + "|";

			// first sight of the account: what is open now is recorded, not judged (an engine restart mid-trade cuts nothing)
			if (riskSeen.Add(ai.Name))
			{
				foreach (Position p in positions) posSnaps[prefix + p.Instrument.FullName] = new PosSnap { Signed = SignedQty(p), Avg = p.AveragePrice };
				// v0.4.15: a saved furthest fill of a trade that closed while the engine was off is dropped
				string sfPrefix = ScaleFromKey(prefix);
				foreach (string k in stateRaw.Keys.Where(k => k.StartsWith(sfPrefix, StringComparison.OrdinalIgnoreCase)
					&& !positions.Any(p => ScaleFromKey(prefix + p.Instrument.FullName).Equals(k, StringComparison.OrdinalIgnoreCase))).ToList())
					stateRaw.Remove(k);
				// v0.4.17: so is a saved first entry
				string fePrefix = FirstEntryKey(prefix);
				foreach (string k in stateRaw.Keys.Where(k => k.StartsWith(fePrefix, StringComparison.OrdinalIgnoreCase)
					&& !positions.Any(p => FirstEntryKey(prefix + p.Instrument.FullName).Equals(k, StringComparison.OrdinalIgnoreCase))).ToList())
					stateRaw.Remove(k);
			}
			// v0.4.19: a breakeven exit is armed only while its position is open
			foreach (string k in beArmed.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
				&& !positions.Any(p => string.Equals(prefix + p.Instrument.FullName, k, StringComparison.OrdinalIgnoreCase))).ToList())
				SetBeArmed(k, 0);
			foreach (string k in beTracks.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
				&& !positions.Any(p => string.Equals(prefix + p.Instrument.FullName, k, StringComparison.OrdinalIgnoreCase))).ToList())
				beTracks.Remove(k);
			// v0.4.17: a first entry is kept only while its position is open (a missed flat event must not carry it into the next trade)
			foreach (string k in firstEntry.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
				&& !positions.Any(p => string.Equals(prefix + p.Instrument.FullName, k, StringComparison.OrdinalIgnoreCase))).ToList())
				ForgetFirstEntry(k);

			// a hard stop with no position to protect would open a trade: cancelled now
			List<Order> orphans = working.Where(o => o.Name == HardStopTag && !positions.Any(p => p.Instrument.FullName == o.Instrument.FullName)).ToList();
			if (orphans.Count > 0) CancelOrders(ai, orphans, "hard stop: the trade is closed");
			// v0.4.19: so would a breakeven exit
			List<Order> beOrphans = working.Where(o => o.Name == BreakEvenTag && !positions.Any(p => p.Instrument.FullName == o.Instrument.FullName)).ToList();
			if (beOrphans.Count > 0) CancelOrders(ai, beOrphans, "breakeven exit: the trade is closed");
			foreach (string k in stopTracks.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
				&& !positions.Any(p => string.Equals(prefix + p.Instrument.FullName, k, StringComparison.OrdinalIgnoreCase))).ToList())
				stopTracks.Remove(k);
			foreach (string k in posSnaps.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && posSnaps[k].Signed != 0
				&& !positions.Any(p => string.Equals(prefix + p.Instrument.FullName, k, StringComparison.OrdinalIgnoreCase))).ToList())
			{
				posSnaps[k] = new PosSnap();
				SetScaleFrom(k, double.NaN);		// v0.4.15
			}

			var stopText = new List<string>();
			foreach (Position p in positions)
			{
				try
				{
					EnsurePrices(p.Instrument);
					if (hand) CheckGrowth(ai, p, now);
					ManageHardStop(ai, p, working, now);
					StopTrack st;
					if (stopTracks.TryGetValue(prefix + p.Instrument.FullName, out st) && !double.IsNaN(st.Tightest))
						stopText.Add(p.Instrument.MasterInstrument.Name + " stop " + Px(st.Tightest));
				}
				catch (Exception ex) { Log(ai.Name + " hard stop error: " + ex.Message); }
				try { ManageBreakEven(ai, p, working, now); }		// v0.4.19 rule 14
				catch (Exception ex) { Log(ai.Name + " breakeven exit error: " + ex.Message); }
			}
			if (hand && !ai.IsLocked) ScanOrders(ai, working);
			// v0.4.0 rule 8 for an account seen after the lock went round, then rules 6 and 7 for the whole account (one
			// position: its hard stop sits on the line, see ManageHardStop)
			AllDoneJoin(ai);
			if (ai.StopDay != ai.DayKey && positions.Any(x => !IsMicro(x.Instrument))) RiskLineCheck(ai, positions);		// v0.4.10; v0.4.17: no daily loss / floor / buffer line in MES (rule 10)
			// done for the day: the account stays flat (EnforceLock also runs in Evaluate for accounts with rules)
			if (ai.StopDay.Length > 0 && ai.StopDay == ai.DayKey) EnforceLock(ai, now);

			// the grid's reason text: the hard stop(s), today's loss against the limit, the floor, and the size allowed now
			if (stopText.Count > 0) ai.StateReason = (ai.StateReason.Length > 0 ? ai.StateReason + " · " : "") + string.Join(", ", stopText);
			if (!ai.IsLocked)
			{
				if (DailyLossFor(ai) > 0 && !double.IsNaN(ai.DayStart) && ai.DayPnl < 0)
					ai.StateReason = (ai.StateReason.Length > 0 ? ai.StateReason + " · " : "") + "down " + (-ai.DayPnl).ToString("N0") + " of " + DailyLossFor(ai).ToString("N0") + " today";
				if (!double.IsNaN(ai.PersonalFloor))
					ai.StateReason = (ai.StateReason.Length > 0 ? ai.StateReason + " · " : "") + "floor " + ai.PersonalFloor.ToString("N0");
				if (hand && now < coolUntil)		// v0.4.19 rule 13
					ai.StateReason = (ai.StateReason.Length > 0 ? ai.StateReason + " · " : "") + "cool-down until " + coolUntil.ToString("HH:mm");
			}
			if (!ai.IsLocked && !ai.MicroOnly)
			{
				int cap = MaxContracts(ai, null);
				ai.StateReason = (ai.StateReason.Length > 0 ? ai.StateReason + " · " : "") + (cap == 0 ? "MES only (room" + FloorNote(ai) + " under " + MicroBackRoom.ToString("N0") + ")" : "max " + cap + " ES or " + (cap * 10) + " MES");
			}
		}

		/// <summary>v0.4.0 rules 6 and 7, account-wide, every tick: flat within LineFlatSlack of the line = done for the day;
		/// positions in more than one instrument (no single stop price can hold the line) are closed at market at it. A single
		/// position is left to its hard stop on the line and that stop's market backstop.</summary>
		private static void RiskLineCheck(AccountInfo ai, List<Position> positions)
		{
			// a locked account can't trade (passed, payout, cap...): its numbers moving (a payout leaving) is not a loss
			if (ai.PriceStale || ai.IsLocked || !LineNumbersSane(ai)) return;
			string kind;
			double level = RiskLevel(ai, out kind);
			if (double.IsNegativeInfinity(level)) return;
			bool multi = positions.Select(p => p.Instrument.FullName).Distinct().Count() > 1;
			if (positions.Count > 0 && !multi) return;
			double after = ai.Value - ai.ExitCost;
			if (after > level + PassDollars + (positions.Count == 0 ? LineFlatSlack : 0)) return;
			string detail = kind == "floor" ? "value " + ai.Value.ToString("N2") + " at the floor " + level.ToString("N2")
				: kind == "buffer" ? "value " + ai.Value.ToString("N2") + ", " + DrawdownBuffer.ToString("N0") + " above the firm's liquidation level " + (level - DrawdownBuffer).ToString("N2")
				: "down " + (ai.DayStart - ai.Value).ToString("N2") + " today";
			if (positions.Count > 0)
			{
				Log(ai.Name + (ShadowMode ? " SHADOW would close " : " <- close ") + "everything at the " + LineName(kind) + ": " + detail + " (positions in more than one instrument)");
				if (!ShadowMode) FlattenAccount(ai, LineName(kind));
			}
			LineHit(ai, kind, detail);
		}

		/// <summary>v0.4.0: the daily loss limit or the start-balance floor closed the account (its stop filled, the market
		/// backstop, or the account check): done for the day whatever the trade itself made. The floor switches off after
		/// it has stopped the account and comes back once the account is up FloorArmProfit again (sitting at the floor the
		/// account would have no room to trade at all).</summary>
		private static void LineHit(AccountInfo ai, string kind, string detail)
		{
			if (ai.DayKey.Length == 0 || ai.StopDay == ai.DayKey) return;
			if (kind == "floor")
			{
				double f = ai.PersonalFloor;
				ai.FloorArmed = false; ai.FloorStart = double.NaN; ai.PersonalFloor = double.NaN;
				Log(ai.Name + " START-BALANCE FLOOR reached: " + detail + (double.IsNaN(f) ? "" : "; the floor is off until the account is worth " + (f + FloorArmProfit).ToString("N2") + " again"));
				DoneForDay(ai, FloorReason, "Floor reached", "Your start-balance floor" + (double.IsNaN(f) ? "" : " (" + f.ToString("N0") + ")") + " was reached: " + detail
					+ ". It switches back on once the account is up " + FloorArmProfit.ToString("N0") + " again");
			}
			else if (kind == "buffer")		// v0.4.12: a small account at its line DrawdownBuffer above the firm's liquidation level
			{
				Log(ai.Name + " DRAWDOWN BUFFER LINE reached: " + detail);
				DoneForDay(ai, BufferReason, "Drawdown buffer", "Kept " + DrawdownBuffer.ToString("N0") + " above the firm's liquidation level: " + detail);
			}
			else
			{
				Log(ai.Name + " DAILY LOSS LIMIT reached: " + detail);
				DoneForDay(ai, DllReason, "Daily loss limit", "Down " + DailyLossFor(ai).ToString("N0") + " today: " + detail);
			}
		}

		// ================================================================ rule 1: the hard stop
		// v0.4.10 (the trader, 2026-12-03 09:10, trading MES: "i'm trading mes right now and i fully expect to not be stopped
		// out today at all, period"): on this trading day a MICRO position has no hard stop, no backstop, no daily-loss or floor
		// stop; the firm's own liquidation is the only end. Hard stops already resting on micro positions are cancelled. From
		// the next trading day the MES rule is back: one $750 stop for the whole position.
		// v0.4.15 (the trader, 2026-12-08: "stops are gone from the MES until we figure out a scale out plan"): no MES stops on any
		// day until NoMicroStops is set false again. Micro positions get no hard stop, no backstop and no daily-loss, floor or
		// buffer line; the firm's own liquidation is the only end. ES keeps every rule.
		// v0.4.17: MES stops are back as rule 10 (one stop MicroStopPoints from the first entry); the lines stay off in MES.
		public static bool NoMicroStops = false;
		private static readonly HashSet<string> noStopCancelled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		private static bool NoMicroStopsToday() { return NoMicroStops || MicroStopPoints <= 0; }

		// ================================================================ v0.4.17: rules 10-12
		public static double MicroStopPoints = 50;			// rule 10: the MES stop's distance from the FIRST entry, whole position; 0 = off
		public static int MaxMicros = 5;					// rule 11: the most MES (any micro) an account may hold; 0 = no extra limit
		public static bool EntryHoursOn = true;				// rule 12: no new ES/MES trade 07:30-08:00 MT or 14:00-16:00 MT (v0.4.18)
		private static readonly Dictionary<string, KeyValuePair<int, double>> firstEntry = new Dictionary<string, KeyValuePair<int, double>>(StringComparer.OrdinalIgnoreCase);	// acct|instrument: side, first entry price
		private static TimeZoneInfo mountainTz;

		private static string FirstEntryKey(string key) { return "firstEntry." + key.Replace(' ', '_'); }

		/// <summary>v0.4.17 rule 10: the first entry of this position (the average when the engine first saw it open), saved so
		/// an engine restart mid-trade keeps it. side = the position's side; one saved for the other side is a new trade.</summary>
		private static double FirstEntry(string key, int side, double avg)
		{
			KeyValuePair<int, double> v;
			if (firstEntry.TryGetValue(key, out v) && v.Key == side && v.Value > 0) return v.Value;
			string s;
			if (stateRaw.TryGetValue(FirstEntryKey(key), out s))
			{
				string[] parts = (s ?? "").Split('|');
				int sd;
				if (parts.Length == 2 && int.TryParse(parts[0], out sd) && sd == side && P(parts[1]) > 0)
				{
					firstEntry[key] = new KeyValuePair<int, double>(side, P(parts[1]));
					return P(parts[1]);
				}
			}
			firstEntry[key] = new KeyValuePair<int, double>(side, avg);
			stateRaw[FirstEntryKey(key)] = side.ToString() + "|" + F(avg);
			SaveState();
			Log(key + " first entry " + Px(avg) + " (" + (side > 0 ? "long" : "short") + "): its MES stop sits " + MicroStopPoints.ToString("0.##") + " points from it");
			return avg;
		}

		/// <summary>v0.4.17: the position is closed: its first entry is forgotten.</summary>
		private static void ForgetFirstEntry(string key)
		{
			bool had = firstEntry.Remove(key);
			if (stateRaw.Remove(FirstEntryKey(key)) || had) SaveState();
		}

		/// <summary>v0.4.17 rule 12: "" = a new ES/MES trade may start now, else why not (plain words). Mountain time.</summary>
		private static string EntryHoursRefusal(DateTime now)
		{
			if (!EntryHoursOn) return "";
			DateTime mt = now;
			try
			{
				if (mountainTz == null) mountainTz = TimeZoneInfo.FindSystemTimeZoneById("Mountain Standard Time");
				mt = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.Local, mountainTz);
			}
			catch { mt = now; }
			int m = mt.Hour * 60 + mt.Minute;
			if (m >= 7 * 60 + 30 && m < 8 * 60) return "no new trades from 07:30 to 08:00 (the first 30 minutes after the open). Adding to or closing a trade is fine.";
			if (m >= 14 * 60 && m < 16 * 60) return "no new trades from 14:00 until the new day starts at 16:00. Adding to or closing a trade is fine.";		// v0.4.18: the evening is open
			return "";
		}

		/// <summary>v0.4.17 rule 10: a filled MES stop is an ordinary (if big) loss: no lock, no done for the day.</summary>
		private static void MicroStopped(AccountInfo ai, string detail)
		{
			Log(ai.Name + " MES STOP: " + detail + " (rule 10: no lock, the account trades on)");
			RaiseCard(CardSeverity.Warning, ai.Name, "MES stop " + ShortName(ai.Name), detail + ". Your " + MicroStopPoints.ToString("0.##")
				+ "-point stop from the first entry. The account is not locked." + ShadowNote(), false, "mesStop-" + ai.Name);
		}

		// ================================================================ v0.4.15: MES scale-in spacing
		// The trader, 2026-12-08, after seven MES adds inside about 20 points: "lets just use 10 points, so i can scale in at
		// exactly 10 points from the lowest or highest last place i scaled into from. so in a long position and the market
		// moving against me, if my last buy in was 7230, i can't add to the long position until 7220. vice versa for shorts.
		// in my favor its free not limited." v0.4.17 (2026-12-10): 15 points (the simulation: same money as 10, about half the
		// blown evals, a full ladder is 4 MES before the 50-point stop). On an account traded by hand, a micro add AGAINST the trade (worse than the
		// average entry) must be ScaleInSpacing points past the furthest entry fill so far (long: the lowest buy, short: the
		// highest sell), and that far from each of the trader's other adds working before it. An add in the trade's favor (at
		// or better than the average entry) is free. Refused like rule 3: a limit or stop is cancelled once accepted, Buy / Sell
		// Mkt from a chart running MicroTradeFlags is never sent, and a fill that breaks it is closed at market (Trim). The
		// size cap still holds.
		public static double ScaleInSpacing = 15;			// points; 0 = off (v0.4.17: 15, was 10)
		private const double SpacingFillSlack = 1.0;		// points a fill may land past the allowed price (slippage on an add that passed) before it is trimmed
		private static readonly Dictionary<string, double> scaleFrom = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);	// account|instrument: the furthest entry fill

		private static string ScaleFromKey(string key) { return "scaleFrom." + key.Replace(' ', '_'); }

		/// <summary>v0.4.15: the furthest entry fill of this position (long: lowest buy, short: highest sell), saved so an engine
		/// restart mid-trade keeps it. Not known: the average entry.</summary>
		private static double ScaleFrom(string key, double avg)
		{
			double v;
			if (scaleFrom.TryGetValue(key, out v)) return v;
			string s;
			if (stateRaw.TryGetValue(ScaleFromKey(key), out s) && P(s) > 0) { scaleFrom[key] = P(s); return P(s); }
			return avg;
		}

		/// <summary>v0.4.15: remember the furthest entry fill (NaN = the position is closed: forget it).</summary>
		private static void SetScaleFrom(string key, double price)
		{
			if (double.IsNaN(price))
			{
				bool had = scaleFrom.Remove(key);
				if (stateRaw.Remove(ScaleFromKey(key)) || had) SaveState();
				return;
			}
			double v;
			if (scaleFrom.TryGetValue(key, out v) && Math.Abs(v - price) < 1e-9) return;
			scaleFrom[key] = price;
			stateRaw[ScaleFromKey(key)] = F(price);
			SaveState();
		}

		/// <summary>v0.4.15: where a working order would fill (limit price, else stop price).</summary>
		private static double OrderLevel(Order o) { return o.OrderType == OrderType.Limit || o.OrderType == OrderType.StopLimit ? o.LimitPrice : o.StopPrice; }

		/// <summary>v0.4.15: "" = this micro add keeps the spacing, else why not (plain words). dir = the position's side, avg = its
		/// average entry, px = where the add fills, furthest = the furthest entry fill, resting = prices of the trader's other
		/// adds working before it (null = none), slack = points a fill may land past the allowed price.</summary>
		private static string SpacingRefusal(Instrument instr, int dir, double avg, double px, double furthest, IEnumerable<double> resting, double slack)
		{
			if (ScaleInSpacing <= 0 || dir == 0 || double.IsNaN(px) || px <= 0 || double.IsNaN(furthest) || furthest <= 0) return "";
			double tol = instr.MasterInstrument.TickSize / 2;
			if (dir > 0 ? px >= avg - tol : px <= avg + tol) return "";		// in the trade's favor (or at the entry): free
			double allowed = dir > 0 ? furthest - ScaleInSpacing : furthest + ScaleInSpacing;
			if (dir > 0 ? px > allowed + slack + tol : px < allowed - slack - tol)
				return "your furthest " + (dir > 0 ? "buy" : "sell") + " in this " + (dir > 0 ? "long" : "short") + " is " + Px(furthest) + ", so the next add is allowed at "
					+ Px(allowed) + (dir > 0 ? " or lower" : " or higher") + " (" + ScaleInSpacing.ToString("0.##") + " points). This one is at " + Px(px) + ".";
			if (resting != null)
				foreach (double r in resting)
					if (r > 0 && (dir > 0 ? r < avg - tol : r > avg + tol) && Math.Abs(px - r) < ScaleInSpacing - tol)
						return "your other add order at " + Px(r) + " is only " + Math.Abs(px - r).ToString("0.##") + " points from this one at " + Px(px)
							+ ". Adds against the trade need " + ScaleInSpacing.ToString("0.##") + " points between them.";
			return "";
		}

		// v0.4.19: the next allowed add level per account|micro product, for charts. Rebuilt whole at the end of every tick, read
		// without the lock (like microRooms). Value: { level, dir (+1 long / -1 short), 1 = the size limit leaves no room }.
		private static volatile Dictionary<string, double[]> nextAdds = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
		private static bool nextAddErrorLogged;

		/// <summary>v0.4.19, for charts: where the next micro add against the trade is allowed on this account (long: at or below
		/// level, short: at or above it). product = the micro's master name (MES). False when flat in it, not a micro, or the
		/// spacing rule is off. full = the position plus its working adds already reach the size limit (no add allowed).</summary>
		public static bool NextAddLevel(string account, string product, out double level, out int dir, out bool full)
		{
			level = double.NaN; dir = 0; full = false;
			double[] v;
			Dictionary<string, double[]> d = nextAdds;
			if (account == null || product == null || !d.TryGetValue(account + "|" + product, out v)) return false;
			level = v[0]; dir = (int)v[1]; full = v[2] > 0;
			return true;
		}

		/// <summary>v0.4.19: engine thread, under the lock, end of each tick. The same measure SpacingRefusal and ScanOrders use:
		/// ScaleInSpacing past the furthest fill, then stepped past any working add (worse than the average) closer than that.</summary>
		private static void BuildNextAdds()
		{
			var d = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
			try
			{
				if (ScaleInSpacing > 0 && !RulesOff)		// v0.5.0: no add rule, no line
					foreach (AccountInfo ai in infos.Values)
					{
						Account a = ai.Account;
						if (a == null) continue;
						List<Position> held;
						lock (a.Positions) held = a.Positions.Where(p => p.MarketPosition != MarketPosition.Flat && p.Instrument != null && IsMicro(p.Instrument)).ToList();
						if (held.Count == 0) continue;
						List<Order> working;
						lock (a.Orders) working = a.Orders.Where(o => o.Instrument != null && (o.OrderState == OrderState.Working || o.OrderState == OrderState.Accepted
							|| o.OrderState == OrderState.PartFilled) && (o.OrderType == OrderType.Limit || o.OrderType == OrderType.StopLimit || o.OrderType == OrderType.StopMarket)).ToList();
						foreach (Position p in held)
						{
							Instrument instr = p.Instrument;
							int signed = SignedQty(p), dir = Math.Sign(signed);
							if (dir == 0) continue;
							double avg = p.AveragePrice, tol = instr.MasterInstrument.TickSize / 2;
							double furthest = ScaleFrom(ai.Name + "|" + instr.FullName, avg);
							var adds = new List<double>();
							int resting = 0;
							foreach (Order o in working)
							{
								if (o.Instrument.FullName != instr.FullName || IsBuy(o.OrderAction) != (dir > 0) || IsEngineOrder(o)) continue;
								double px = OrderLevel(o);
								if (px <= 0 || (dir > 0 ? px >= avg - tol : px <= avg + tol)) continue;		// in the trade's favor: free, not spaced
								adds.Add(px); resting += Math.Max(0, o.Quantity - o.Filled);
							}
							double level = furthest - dir * ScaleInSpacing;
							foreach (double r in dir > 0 ? adds.OrderByDescending(x => x) : adds.OrderBy(x => x))
								if (Math.Abs(level - r) < ScaleInSpacing - tol) level = r - dir * ScaleInSpacing;
							bool full = Math.Abs(signed) + resting >= MaxContracts(ai, instr);
							d[ai.Name + "|" + instr.MasterInstrument.Name] = new[] { level, dir, full ? 1.0 : 0.0 };
						}
					}
			}
			catch (Exception ex)
			{
				if (!nextAddErrorLogged) { nextAddErrorLogged = true; Log("next add level for the chart: " + ex.Message); }
			}
			nextAdds = d;
		}

		// ================================================================ v0.5.0: all rules off, and the $500 exit
		/// <summary>The trader's one rule (2026-12-15: "everytime it hits $500 drop 1 contract. if i'm hollding 1 contract i go
		/// flat, if i'm holding 2 contracts drop 1. then if that 1 contract continues open unrealized pnl loss then close it at
		/// 500"): whenever a position's open (unrealized) loss reaches this many dollars, 1 contract closes at market. 0 = off.</summary>
		public static double DescaleDollars = 500;
		private const string DescaleTag = "Descale";
		private sealed class DescaleTrack { public int QtyAtDrop; public DateTime SentAt = DateTime.MinValue; public int Rejects; public Order Order; }
		private static readonly Dictionary<string, DescaleTrack> descaleTracks = new Dictionary<string, DescaleTrack>(StringComparer.OrdinalIgnoreCase);	// acct|instrument
		private static readonly HashSet<string> rulesOffCancelled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		private static readonly HashSet<string> rulesOffSaid = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		private static bool rulesOffCleared;

		/// <summary>v0.5.0: once the rules are off, what they left behind goes: the engine's resting hard stops and breakeven
		/// exits (nothing manages them now, and one resting with the trade gone could open a new one), every done-for-the-day
		/// lock (a stop-out, the loss lines, one done = all done) and micros only.</summary>
		private static void RulesOffCleanup(AccountInfo ai, DateTime now)
		{
			if (!rulesOffCleared)
			{
				rulesOffCleared = true;
				Log("ALL RULES OFF (v0.5.0, from " + RulesOffFrom.ToString("yyyy-MM-dd HH:mm") + "): no stops, no cool-down, no breakeven rules, no add or size limits, no trading hours, no micros only, no loss lines or done-for-the-day. The one rule: a position $"
					+ DescaleDollars.ToString("N0") + " down in open loss closes 1 contract, again at every $" + DescaleDollars.ToString("N0") + ".");
				foreach (string firm in allDoneByFirm.Keys.ToList())
				{
					foreach (Card c in cards.Where(c => c.Key == "alldone-" + firm && !c.Acked)) c.Acked = true;
					ClearCard("alldone-" + firm);
				}
				allDoneByFirm.Clear();
				RaiseCard(CardSeverity.Info, "", "All rules are off", "Your rules are gone: no stops, no cool-down, no breakeven rules, no limits, no lockouts. Only yours stay: an MES position $"
					+ DescaleDollars.ToString("N0") + " down closes 1 contract, again at every $" + DescaleDollars.ToString("N0") + " until you're flat (ES has no exit rule); and the rising floor, ES and MES: once your closed balance is "
					+ TrailFloorArm.ToString("N0") + " over the start, the floor is your best closed balance less " + TrailFloorGap.ToString("N0") + ", and reaching it closes everything.", false, "rules-off");
				SaveState();
			}
			List<Order> mine;
			lock (ai.Account.Orders) mine = ai.Account.Orders.Where(o => IsWorking(o) && (o.Name == HardStopTag || o.Name == BreakEvenTag) && rulesOffCancelled.Add(OrderKey(o))).ToList();
			if (mine.Count > 0) CancelOrders(ai, mine, "all rules off: the engine's stop / breakeven exit is removed");
			if (ai.StopDay.Length > 0)
			{
				if (ai.LockReason == ai.StopDayWhy || (ai.LockReason ?? "").StartsWith(DonePrefix, StringComparison.Ordinal)) ai.LockReason = "";
				ai.StopDay = ""; ai.StopDayWhy = "";
				foreach (Card c in cards.Where(c => (c.Key == "stopday-" + ai.Name || c.Key == "relock-" + ai.Name) && !c.Acked)) c.Acked = true;
				ClearCard("stopday-" + ai.Name); ClearCard("relock-" + ai.Name);
				Log(ai.Name + " done-for-the-day lock lifted: all rules off");
				SaveState();
			}
			if (ai.MicroOnly) EndMicro(ai, "all rules off (v0.5.0)");
			if (rulesOffSaid.Add(ai.Name)) Log(ai.Name + " rules off: only the $" + DescaleDollars.ToString("N0") + " exit applies" + (HandTraded(ai) ? "" : " (a follower: it follows the leader's exits)"));
		}

		/// <summary>v0.5.0, the $500 exit, on every account traded by hand (leader, watched, or every account when there is no
		/// leader). A follower follows the leader: a contract the leader drops is dropped on it too (reconciliation), and the
		/// leader going flat closes it. One contract at a time: the next waits until the position shows the smaller size.</summary>
		private static void DescaleTick(AccountInfo ai, DateTime now)
		{
			if (DescaleDollars <= 0 || !HandTraded(ai) || ai.PriceStale) return;
			List<Position> positions;
			lock (ai.Account.Positions) positions = ai.Account.Positions.Where(p => p != null && p.Instrument != null && p.MarketPosition != MarketPosition.Flat && p.Quantity > 0).ToList();
			foreach (string k in descaleTracks.Keys.Where(k => k.StartsWith(ai.Name + "|", StringComparison.OrdinalIgnoreCase) && !positions.Any(p => (ai.Name + "|" + p.Instrument.FullName).Equals(k, StringComparison.OrdinalIgnoreCase))).ToList())
				descaleTracks.Remove(k);
			foreach (Position p in positions)
			{
				Instrument instr = p.Instrument;
				if (!IsMicro(instr)) continue;		// MES only (the trader: "this does not apply to the ES, only MES")
				string key = ai.Name + "|" + instr.FullName;
				double last = RiskLast(instr);
				if (double.IsNaN(last) || last <= 0) continue;
				double open = p.GetUnrealizedProfitLoss(PerformanceUnit.Currency, last);
				if (double.IsNaN(open) || open > -DescaleDollars) continue;
				DescaleTrack t;
				if (descaleTracks.TryGetValue(key, out t) && p.Quantity >= t.QtyAtDrop)
				{
					if ((now - t.SentAt).TotalSeconds < (t.Rejects >= 3 ? 30 : 5)) continue;		// the last one is on its way
					// it filled and the position has not caught up yet: never a second one (it could turn the trade around)
					if (t.Order != null && t.Order.Filled > 0 && (now - t.SentAt).TotalSeconds < 30) continue;
				}
				bool live;
				lock (ai.Account.Orders) live = ai.Account.Orders.Any(o => o.Name == DescaleTag && o.Instrument.FullName == instr.FullName && IsLive(o));
				if (live) continue;
				int side = p.MarketPosition == MarketPosition.Long ? 1 : -1;
				OrderAction exit = side > 0 ? OrderAction.Sell : OrderAction.BuyToCover;
				int rejects = t != null ? t.Rejects : 0;
				DescaleTrack nt = new DescaleTrack { QtyAtDrop = p.Quantity, SentAt = now, Rejects = rejects };
				descaleTracks[key] = nt;
				string what = (side > 0 ? "long " : "short ") + p.Quantity + " " + instr.FullName + " from " + Px(p.AveragePrice);
				nt.Order = Send(ai, instr, exit, OrderType.Market, 1, 0, 0, "", DescaleTag, TimeInForce.Day, Core.Globals.MaxDate,
					DescaleTag + ": " + exit + " 1 " + instr.FullName + " at market (" + what + " is $" + (-open).ToString("N2") + " down: the $" + DescaleDollars.ToString("N0") + " exit)");
				RaiseCard(CardSeverity.Info, ai.Name, (p.Quantity > 1 ? "1 contract out " : "Out ") + ShortName(ai.Name), what + " reached $" + DescaleDollars.ToString("N0") + " down: 1 contract closed"
					+ (p.Quantity > 1 ? ", " + (p.Quantity - 1) + " still on." : ", flat now.") + ShadowNote(), false, "descale-" + ai.Name);
			}
		}

		/// <summary>v0.5.0, the trader's floor, every account, ES and MES alike (2026-12-15: "a rising floor. its $1000 above the
		/// opening account balance of 50K. if i get to 51,050 then the floor raises to 50.050. it trails closed profit,
		/// realized pnl by 1000 so if i hit 51,500, the new floor is 50.500. at which time if 50.500 gets hit it closes all
		/// positions"): the highest closed balance (cash) less TrailFloorGap, on once that high reaches start + TrailFloorArm.
		/// The account worth the floor or less (an open trade counts) with anything open: everything is closed. No lock.</summary>
		public static double TrailFloorArm = 1000, TrailFloorGap = 1000;
		private static readonly Dictionary<string, DateTime> trailFlattened = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
		private static readonly Dictionary<string, double> trailSaid = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

		private static double TrailHigh(AccountInfo ai)
		{
			string s;
			return stateRaw.TryGetValue(ai.Name + ".trailHigh", out s) ? P(s) : double.NaN;
		}

		private static void SetTrailHigh(AccountInfo ai, double v)
		{
			stateRaw[ai.Name + ".trailHigh"] = F(v);
			SaveState();
		}

		/// <summary>Money that left with no trade (a payout, a withdrawal) is not a loss: the high comes down with it.</summary>
		private static void TrailFloorPaid(AccountInfo ai, double paid)
		{
			double h = TrailHigh(ai);
			if (double.IsNaN(h) || paid <= 0) return;
			SetTrailHigh(ai, h - paid);
			Log(ai.Name + " floor: " + paid.ToString("N2") + " left the account with no trade (a payout or withdrawal), so the closed-balance high is " + (h - paid).ToString("N2"));
		}

		private static void TrailFloorTick(AccountInfo ai, DateTime now)
		{
			if (TrailFloorGap <= 0 || ai.Rules == null) return;
			double start = ai.Rules.StartBalance;
			if (start <= 0 || double.IsNaN(ai.Cash) || ai.Cash <= 0) return;
			double high = TrailHigh(ai);
			// flat at exactly the start balance after a high over it: the account was reset by the firm; the floor starts again
			bool reset = !double.IsNaN(high) && high >= start + TrailFloorArm && ai.OpenContracts <= 0 && Math.Abs(ai.Cash - start) < 0.5;
			if (reset) Log(ai.Name + " floor: the account is back at its start balance " + start.ToString("N2") + " (a reset), so the floor starts again");
			if (double.IsNaN(high) || ai.Cash > high + 0.005 || reset)
			{
				high = ai.Cash;
				SetTrailHigh(ai, high);
			}
			if (high < start + TrailFloorArm) return;
			double floor = high - TrailFloorGap;
			double said;
			bool firstSay = !trailSaid.TryGetValue(ai.Name, out said);
			if (firstSay || Math.Abs(said - floor) > 0.005)
			{
				trailSaid[ai.Name] = floor;
				Log(ai.Name + " FLOOR " + floor.ToString("N2") + " (closed-balance high " + high.ToString("N2") + " less " + TrailFloorGap.ToString("N0") + ")");
				if (firstSay)
					RaiseCard(CardSeverity.Info, ai.Name, "Floor " + floor.ToString("N0") + " " + ShortName(ai.Name), "Your closed balance has been " + high.ToString("N0") + ", so this account's floor is "
						+ floor.ToString("N0") + ". It rises with every new closed high; reaching it closes everything on the account.", false, "trailfloor-on-" + ai.Name);
			}
			if (ai.PriceStale || double.IsNaN(ai.Value) || ai.Value > floor + 0.005 || ai.OpenContracts <= 0) return;
			DateTime last;
			if (trailFlattened.TryGetValue(ai.Name, out last) && (now - last).TotalSeconds < 10) return;
			trailFlattened[ai.Name] = now;
			Log(ai.Name + " FLOOR HIT: value " + ai.Value.ToString("N2") + " <= floor " + floor.ToString("N2") + " (closed-balance high " + high.ToString("N2") + ")" + (ShadowMode ? ": SHADOW, nothing closed" : ": closing everything"));
			if (!ShadowMode) FlattenAccount(ai, "the floor " + floor.ToString("N2"));
			RaiseCard(CardSeverity.Critical, ai.Name, "Floor hit " + ShortName(ai.Name), "The account reached its floor of " + floor.ToString("N0") + " (your closed-balance high " + high.ToString("N0")
				+ " less " + TrailFloorGap.ToString("N0") + "). Everything on it was closed." + ShadowNote(), false, "trailfloor-" + ai.Name);
		}

		private static void DescaleEvent(OrderEventArgs e, Order o, AccountInfo ai)
		{
			string key = ai.Name + "|" + o.Instrument.FullName;
			if (e.OrderState == OrderState.Filled)
			{
				DescaleTrack t;
				if (descaleTracks.TryGetValue(key, out t)) t.Rejects = 0;
				Log(ai.Name + " $" + DescaleDollars.ToString("N0") + " exit filled: " + o.OrderAction + " " + o.Filled + " " + o.Instrument.FullName + " at " + Px(o.AverageFillPrice));
			}
			else if (e.OrderState == OrderState.Rejected)
			{
				DescaleTrack t;
				if (descaleTracks.TryGetValue(key, out t)) t.Rejects++;
				string why = ((e.Comment ?? "").Trim() + (e.Error != ErrorCode.NoError ? " [" + e.Error + "]" : "")).Trim();
				Log(ai.Name + " $" + DescaleDollars.ToString("N0") + " exit REJECTED: " + o.Instrument.FullName + (why.Length > 0 ? " (" + why + ")" : ""));
				RaiseCard(CardSeverity.Critical, ai.Name, "Exit refused " + ShortName(ai.Name), "Closing 1 contract at $" + DescaleDollars.ToString("N0") + " down was refused by the broker"
					+ (why.Length > 0 ? " (" + why + ")" : "") + ". It tries again; close it by hand if you want out now.", true, "descale-rej-" + ai.Name);
			}
		}

		// ================================================================ v0.4.19: rules 13 (cool-down) and 14 (breakeven exit)
		public static double CoolDownMinutes = 15;			// rule 13: no new trade this long after a losing trade closes on an account traded by hand; 0 = off
		public static int BreakEvenFromQty = 2;				// rule 14: an MES position this big or bigger, under water, gets a resting exit at breakeven; 0 = off
		public static double ProfitLockPoints = 30;			// rule 15: this many points past the average entry, the hard stop goes to breakeven; 0 = off
		private const double ScratchPoints = 1.0;			// rule 13: a trade closed this close to breakeven (points a contract, any exit) is breakeven, not a loss
		private const string BreakEvenTag = "BreakEven";
		private static DateTime coolUntil = DateTime.MinValue;		// rule 13: no new trade before this (state coolUntil, in ticks)
		private static string coolWhy = "";							// the trade that started it (state coolWhy)
		private static long coolTicksShown;							// coolUntil for charts (read without the lock)
		private static volatile string coolWhyShown = "";
		private static bool coolLoaded;
		private static DateTime lastCoolScan = DateTime.MinValue;

		/// <summary>v0.4.19 rule 13: what the cool-down check knows about one account and instrument.</summary>
		private sealed class CoolKey
		{
			public int Base;											// the position before the first fill in NinjaTrader's list (not 0: that trade's entry is missing)
			public DateTime OffSince = DateTime.MinValue;				// since when the fills and the position disagree
			public bool Pending;										// first looks: nothing judged until Base has held for a second
			public DateTime BaseAt = DateTime.MinValue;					// when Base was last set during the first looks
			public readonly HashSet<string> Judged = new HashSet<string>();	// the fills that closed trades already judged (or history)
		}
		private static readonly Dictionary<string, CoolKey> coolKeys = new Dictionary<string, CoolKey>(StringComparer.OrdinalIgnoreCase);	// acct|instrument

		/// <summary>v0.4.19 rule 13, for charts: true while no new trade is allowed; until = when it ends (this computer's time),
		/// why = the trade that started it.</summary>
		public static bool CoolDownActive(out DateTime until, out string why)
		{
			if (RulesOff) { until = DateTime.MinValue; why = ""; return false; }		// v0.5.0
			long t = System.Threading.Interlocked.Read(ref coolTicksShown);
			until = new DateTime(t);
			why = coolWhyShown ?? "";
			return t > DateTime.Now.Ticks;
		}

		private static void CoolDownLoad()
		{
			if (coolLoaded) return;
			coolLoaded = true;
			string s;
			long t;
			if (stateRaw.TryGetValue("coolUntil", out s) && long.TryParse(s, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out t)
				&& t > 0 && t < DateTime.MaxValue.Ticks)
				coolUntil = new DateTime(t);
			if (stateRaw.TryGetValue("coolWhy", out s)) coolWhy = s ?? "";
			System.Threading.Interlocked.Exchange(ref coolTicksShown, coolUntil.Ticks);
			coolWhyShown = coolWhy;
		}

		/// <summary>v0.4.19 rule 13: "" = a new trade may start now, else why not (plain words). fresh = look at the fills now (an
		/// order or a new position being judged); otherwise at most every 0.2 s.</summary>
		private static string CoolDownRefusal(DateTime now, bool fresh = false)
		{
			if (CoolDownMinutes <= 0) return "";
			CoolDownScan(now, fresh);
			if (now >= coolUntil) return "";
			return "cool-down after a losing trade" + (coolWhy.Length > 0 ? " (" + coolWhy + ")" : "") + ": no new trades until " + coolUntil.ToString("HH:mm") + ". Closing a trade is fine.";
		}

		private static string FillId(Execution x)
		{
			return !string.IsNullOrEmpty(x.ExecutionId) ? x.ExecutionId
				: x.Time.Ticks + "|" + x.Price.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" + x.Quantity + "|" + (int)x.MarketPosition;
		}

		/// <summary>v0.4.19 rule 13: the name of the order behind a fill ("" = not known).</summary>
		private static string FillOrderName(Execution x)
		{
			string n = x.Order != null ? x.Order.Name : null;
			return string.IsNullOrEmpty(n) ? (x.Name ?? "") : n;
		}

		/// <summary>v0.4.19 rule 13: a trade the engine made, not the trader: opened by an engine order (a copy, a fix, a stop or
		/// exit that over-filled into the other side), or closed by a swap to the micro or a trim of an order the rules refused
		/// (an attempt in the closed hours or in the cool-down does not start or stretch one). A swap's micro leg stands for the
		/// trader's own trade, so a trade it opened counts.</summary>
		private static bool EngineTrade(string openName, string closeName)
		{
			string o = openName ?? "", c = closeName ?? "";
			bool engineOpen = o != SwapTag && (o.StartsWith(CopyTag) || o == FixTag || o == ChaseTag || o == FlatTag || o == HardStopTag || o == TrimTag || o == BreakEvenTag);
			return engineOpen || c == SwapTag || c == TrimTag;
		}

		/// <summary>v0.4.19 rule 13: one flat-to-flat trade from the fills.</summary>
		private sealed class ClosedTrade
		{
			public string Id;			// the fill that closed it
			public double Points;		// its result in points x contracts (NaN = its entry is not in the list)
			public DateTime At;			// that fill's time
			public bool Engine;			// made by the engine's own orders (EngineTrade)
			public bool Scratch;		// closed within ScratchPoints a contract of breakeven, however it was closed: breakeven, not a loss
		}
		private static readonly HashSet<string> coolErrorSaid = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		/// <summary>v0.4.19 rule 13: every trade on an account traded by hand, replayed from NinjaTrader's own fills (flat to flat,
		/// before commissions). A trade that closed at a loss since the last look starts the cool-down, CoolDownMinutes from the
		/// fill that closed it. The first look at an account and instrument (engine start, a new build) waits until the fills and
		/// the position have agreed for a second, then judges only trades closed in the last CoolDownMinutes; a trade whose entry
		/// is not in the list is not judged; a trade opened the other way within 5 s of a hard stop or breakeven exit (the race the
		/// position guard closes) counts as the engine's; while the fills and the position
		/// disagree (one arrived before the other) nothing is judged, and if they keep disagreeing for 10 s the check starts again
		/// from there. Never throws.</summary>
		private static void CoolDownScan(DateTime now, bool fresh = false)
		{
			if (CoolDownMinutes <= 0) return;
			CoolDownLoad();
			if (!fresh && now >= lastCoolScan && (now - lastCoolScan).TotalMilliseconds < 200) return;
			lastCoolScan = now;
			if ((now - engineStart).TotalSeconds < 20) return;		// the fill lists load after the connection: the first look waits for them
			foreach (AccountInfo ai in infos.Values)
			{
				if (ai.Account == null || !ai.Connected || ai.Excluded || !HandTraded(ai)) continue;
				string an = ai.Account.Name ?? "";
				if (an.StartsWith("Sim", StringComparison.OrdinalIgnoreCase) || an.StartsWith("Playback", StringComparison.OrdinalIgnoreCase)
					|| an.StartsWith("Backtest", StringComparison.OrdinalIgnoreCase)) continue;		// practice accounts and the self test
				try
				{
					CoolDownScanAccount(ai, now);
					coolErrorSaid.Remove(ai.Name);
				}
				catch (Exception ex) { if (coolErrorSaid.Add(ai.Name)) Log(ai.Name + " cool-down check error: " + ex.Message); }
			}
		}

		private static void CoolDownScanAccount(AccountInfo ai, DateTime now)
		{
			List<Execution> all;
			lock (ai.Account.Executions) all = ai.Account.Executions.Where(f => f != null && f.Instrument != null && f.Quantity > 0).ToList();
			foreach (var g in all.GroupBy(f => f.Instrument.FullName))
			{
				string key = ai.Name + "|" + g.Key;
				Instrument instr = g.First().Instrument;
				List<Execution> fills = g.OrderBy(f => f.Time).ToList();
				int pos0 = SignedQty(PositionOf(ai.Account, instr)) - fills.Sum(f => f.MarketPosition == MarketPosition.Long ? f.Quantity : -f.Quantity);
				int pos = pos0;
				bool known = pos0 == 0;
				double cash = 0;
				string openName = "";
				int entryQty = 0;		// contracts opened in this trade (with its adds)
				bool raceOpen = false;
				string lastCloseName = "";
				int lastCloseDir = 0;
				DateTime lastCloseAt = DateTime.MinValue;
				var closed = new List<ClosedTrade>();
				foreach (Execution x in fills)
				{
					int d = x.MarketPosition == MarketPosition.Long ? 1 : -1, q = x.Quantity;
					while (q > 0)
					{
						if (pos == 0)		// this fill opens a trade
						{
							openName = FillOrderName(x);
							// opened the other way within 5 s of a hard stop or breakeven exit closing the last one: the race the
							// position guard closes at once (the trader's own stop or target filling too), not a trade of the trader's
							raceOpen = (lastCloseName == HardStopTag || lastCloseName == BreakEvenTag) && d == lastCloseDir
								&& (x.Time - lastCloseAt).TotalSeconds <= 5;
						}
						int take = pos != 0 && Math.Sign(pos) != d ? Math.Min(q, Math.Abs(pos)) : q;
						if (pos == 0 || Math.Sign(pos) == d) entryQty += take;
						pos += d * take;
						cash -= d * take * x.Price;
						q -= take;
						if (pos == 0)
						{
							string closeName = FillOrderName(x);
							closed.Add(new ClosedTrade { Id = FillId(x), Points = known ? cash : double.NaN, At = x.Time, Engine = raceOpen || EngineTrade(openName, closeName),
								Scratch = entryQty > 0 && cash >= -ScratchPoints * entryQty });
							cash = 0;
							entryQty = 0;
							known = true;
							lastCloseName = closeName;
							lastCloseDir = d;
							lastCloseAt = x.Time;
						}
					}
				}
				CoolKey ck;
				if (!coolKeys.TryGetValue(key, out ck))
				{
					// first look: a fill can be in the list before the position shows it, so this look only notes where things
					// stand; the trades are judged once the fills and the position have agreed for a second
					coolKeys[key] = new CoolKey { Base = pos0, Pending = true, BaseAt = now };
					continue;
				}
				bool first = ck.Pending;
				if (first)
				{
					if (pos0 != ck.Base) { ck.Base = pos0; ck.BaseAt = now; continue; }
					if ((now - ck.BaseAt).TotalSeconds < 1) continue;
					ck.Pending = false;
				}
				else if (pos0 != ck.Base)
				{
					if (ck.OffSince == DateTime.MinValue) ck.OffSince = now;
					if ((now - ck.OffSince).TotalSeconds < 10) continue;		// a fill and its position update arriving apart
					ck.Base = pos0;
					ck.OffSince = DateTime.MinValue;
					foreach (ClosedTrade c in closed) ck.Judged.Add(c.Id);
					Log(key + " cool-down check: the fills and the position kept disagreeing; judging starts again from here");
					continue;
				}
				ck.OffSince = DateTime.MinValue;
				foreach (ClosedTrade c in closed)
				{
					if (!ck.Judged.Add(c.Id)) continue;		// judged before
					// the fill's own time when it is believable (this computer's clock, within the last CoolDownMinutes)
					bool recent = c.At <= now.AddMinutes(1) && c.At >= now.AddMinutes(-CoolDownMinutes);
					if (first && !recent) continue;							// first look: older trades are history
					if (double.IsNaN(c.Points)) continue;					// its entry is not in the list
					if (c.At < now.AddMinutes(-CoolDownMinutes)) continue;	// closed long ago (a list that loaded late)
					double usd = c.Points * instr.MasterInstrument.PointValue;
					string res = (usd >= 0 ? "+" : "-") + "$" + Math.Abs(usd).ToString("N2");
					if (c.Engine) { Log(key + " trade closed " + res + " by the engine's own orders: no cool-down"); continue; }
					if (usd >= -0.005) { Log(key + " trade closed " + res + ": no cool-down"); continue; }
					if (c.Scratch) { Log(key + " trade closed " + res + ", within " + ScratchPoints.ToString("0.##") + " point a contract of breakeven (breakeven, not a loss): no cool-down"); continue; }
					StartCoolDown(ai, instr, usd, recent ? c.At : now, now);
					// a position open now began after that loss: judged again as a new trade (closed while the cool-down runs)
					if (!first && PositionOf(ai.Account, instr) != null) posSnaps[key] = new PosSnap();
				}
			}
		}

		/// <summary>v0.4.19 rule 13: a trade closed at a loss (at from): no new trade on any account until from + CoolDownMinutes.</summary>
		private static void StartCoolDown(AccountInfo ai, Instrument instr, double usd, DateTime from, DateTime now)
		{
			DateTime until = from.AddMinutes(CoolDownMinutes);
			Log(ai.Name + " " + instr.FullName + " trade closed at a loss of $" + (-usd).ToString("N2") + " at " + from.ToString("HH:mm:ss") + ": COOL-DOWN (rule 13), no new trades on any account until " + until.ToString("HH:mm:ss"));
			if (until <= now || until <= coolUntil) return;
			coolUntil = until;
			coolWhy = ShortName(ai.Name) + " " + instr.MasterInstrument.Name + " -$" + (-usd).ToString("N2");
			stateRaw["coolUntil"] = coolUntil.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);
			stateRaw["coolWhy"] = coolWhy;
			System.Threading.Interlocked.Exchange(ref coolTicksShown, coolUntil.Ticks);
			coolWhyShown = coolWhy;
			SaveState();
			RaiseCard(CardSeverity.Warning, "", "Cool-down until " + until.ToString("HH:mm"), "Your " + instr.MasterInstrument.Name + " trade on " + ShortName(ai.Name) + " closed at a loss of $"
				+ (-usd).ToString("N2") + ". No new trades on any account for " + CoolDownMinutes.ToString("0.##") + " minutes, until " + until.ToString("HH:mm")
				+ ". Closing a trade is fine. Your history: trades taken within 15 minutes after a loss lost money; waiting 15 minutes made money." + ShadowNote(), false, "cooldown");
		}

		/// <summary>v0.4.19 rule 14: one position's breakeven exit.</summary>
		private sealed class BeTrack
		{
			public int Side;
			public double Sent = double.NaN;			// the price the engine last sent or set (or the trader's closer one it adopted)
			public DateTime LastSubmit = DateTime.MinValue, LastChange = DateTime.MinValue, ForeignCancelAt = DateTime.MinValue;
			public int Rejects;
			public Order Order;							// the one sent or adopted: once it has filled, never a second one while the position catches up
			public DateTime FillSeen = DateTime.MinValue;
		}
		private static readonly Dictionary<string, BeTrack> beTracks = new Dictionary<string, BeTrack>(StringComparer.OrdinalIgnoreCase);		// acct|instrument
		private static readonly Dictionary<string, int> beArmed = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);				// acct|instrument: the side armed
		private static readonly Dictionary<string, KeyValuePair<int, DateTime>> beFills = new Dictionary<string, KeyValuePair<int, DateTime>>(StringComparer.OrdinalIgnoreCase);	// acct|instrument: side the filled exit closed, when

		/// <summary>v0.4.19 rule 14: is this position's breakeven exit armed? Kept in memory only: after an engine restart a
		/// breakeven exit still working at the broker is adopted (ManageBreakEven), and a position without one is judged afresh
		/// (a saved flag could arm a new trade that opened while the engine was off).</summary>
		private static bool BeArmed(string key, int side)
		{
			int v;
			return beArmed.TryGetValue(key, out v) && v == side;
		}

		/// <summary>v0.4.19 rule 14: arm (side +1 / -1) or forget (0).</summary>
		private static void SetBeArmed(string key, int side)
		{
			if (side == 0) beArmed.Remove(key);
			else beArmed[key] = side;
		}

		/// <summary>v0.4.19 rule 14, every account (like the hard stop): an MES position of BreakEvenFromQty or more that is under
		/// water by a tick is armed; from then until the trade closes it has one resting limit for the whole position at its
		/// breakeven (the average entry rounded to the tick on the safe side). It follows every add; moved closer to the market by
		/// the trader it stays there, moved further away it goes back, cancelled it comes back StopReplaceSeconds later.</summary>
		private static void ManageBreakEven(AccountInfo ai, Position p, List<Order> working, DateTime now)
		{
			if (p == null || p.MarketPosition == MarketPosition.Flat || p.Quantity <= 0 || ai.Account == null) return;
			Instrument instr = p.Instrument;
			if (!IsMicro(instr)) return;
			string key = ai.Name + "|" + instr.FullName;
			int side = p.MarketPosition == MarketPosition.Long ? 1 : -1;
			double tick = instr.MasterInstrument.TickSize;
			double tol = tick > 0 ? tick / 2 : 1e-9;
			List<Order> mine = working.Where(o => o.Name == BreakEvenTag && o.Instrument.FullName == instr.FullName && o.Account == ai.Account).ToList();
			List<Order> drop = mine.Where(o => IsBuy(o.OrderAction) == (side > 0)).ToList();		// one that would add to the trade
			mine.RemoveAll(o => drop.Contains(o));
			if (mine.Count > 1) { drop.AddRange(mine.Skip(1)); mine = mine.Take(1).ToList(); }
			if (drop.Count > 0) CancelOrders(ai, drop, "breakeven exit: wrong side or a second one");
			Order be = mine.FirstOrDefault();
			bool armed = BeArmed(key, side);
			if (!armed && be != null) { SetBeArmed(key, side); armed = true; }		// placed before an engine restart
			double bePx = StopPriceAt(instr.MasterInstrument, side, p.AveragePrice, 0);	// long: rounded up, short: down (never worse than the average)
			if (!armed)
			{
				if (BreakEvenFromQty <= 0 || p.Quantity < BreakEvenFromQty) return;
				StopTrack pst;
				if (stopTracks.TryGetValue(key, out pst) && pst.Side == side && pst.ProfitLocked) return;		// rule 15: its stop is at breakeven already
				double last = RiskLast(instr);
				if (double.IsNaN(last) || ai.PriceStale) return;
				if (side > 0 ? last > bePx - tick + tol : last < bePx + tick - tol) return;		// not a tick under water: the limit would fill at once
				SetBeArmed(key, side);
				Log(key + " BREAKEVEN EXIT armed (rule 14): " + (side > 0 ? "long " : "short ") + p.Quantity + " from " + Px(p.AveragePrice) + " is under water (last " + Px(last)
					+ "); the whole position closes at " + Px(bePx));
				if (HandTraded(ai))
					RaiseCard(CardSeverity.Info, ai.Name, "Breakeven exit " + ShortName(ai.Name), p.Quantity + " " + instr.FullName + " is under water: a limit order closes the whole position at breakeven "
						+ Px(bePx) + ". It moves with your adds and can be moved closer, never further away or off." + ShadowNote(), false, "be-" + ai.Name);
			}
			BeTrack bt;
			if (!beTracks.TryGetValue(key, out bt) || bt.Side != side) { bt = new BeTrack { Side = side }; beTracks[key] = bt; }
			if (be != null) { bt.Order = be; bt.FillSeen = DateTime.MinValue; }
			double want = bePx;
			// moved closer to the market by the trader (long: lower, short: higher): kept while it is closer than breakeven
			if (be != null && be.OrderState != OrderState.PartFilled && be.LimitPrice > 0 && (side > 0 ? be.LimitPrice < want - tol : be.LimitPrice > want + tol))
			{
				want = be.LimitPrice;
				bt.Sent = want;
			}

			if (be == null)
			{
				// it filled a moment ago and the position has not caught up yet (its Filled event waits for the engine lock): never a
				// second one, which would fill at once and open a trade the other way. Still open 5 s later (an add raced it): what
				// is left gets a new one.
				if (bt.Order != null && bt.Order.Filled > 0)
				{
					if (bt.FillSeen == DateTime.MinValue) bt.FillSeen = now;
					if ((now - bt.FillSeen).TotalSeconds < 5) return;
					bt.Order = null;
					bt.FillSeen = DateTime.MinValue;
				}
				if ((now - bt.LastSubmit).TotalSeconds < (bt.Rejects >= 3 ? 30 : 3)) return;		// one on its way, or the broker keeps refusing
				bool onItsWay, closing;
				lock (ai.Account.Orders)
				{
					onItsWay = ai.Account.Orders.Any(o => o.Name == BreakEvenTag && o.Instrument.FullName == instr.FullName && IsLive(o) && !IsWorking(o));
					// a market order on its way (the copier closing a follower, a lock or backstop close, Close): it may be closing
					// the trade right at this price, so the exit waits for it (a second exit could open a trade the other way)
					closing = ai.Account.Orders.Any(o => o.OrderType == OrderType.Market && o.Instrument.FullName == instr.FullName && IsLive(o));
				}
				if (onItsWay || closing) return;		// sent, not accepted yet: never a second one
				if (bt.ForeignCancelAt != DateTime.MinValue && (now - bt.ForeignCancelAt).TotalSeconds < StopReplaceSeconds) return;	// Close may be closing the trade
				bool putBack = bt.ForeignCancelAt != DateTime.MinValue;
				bt.ForeignCancelAt = DateTime.MinValue;
				bt.LastSubmit = now;
				bt.Sent = want;
				OrderAction exit = side > 0 ? OrderAction.Sell : OrderAction.BuyToCover;
				bt.Order = Send(ai, instr, exit, OrderType.Limit, p.Quantity, want, 0, "", BreakEvenTag, TimeInForce.Day, Core.Globals.MaxDate,
					BreakEvenTag + ": " + exit + " " + p.Quantity + " " + instr.FullName + " limit " + Px(want) + " (" + (side > 0 ? "long " : "short ") + p.Quantity + " from " + Px(p.AveragePrice) + ", rule 14)");
				if (putBack && HandTraded(ai))
					RaiseCard(CardSeverity.Warning, ai.Name, "Breakeven exit put back " + ShortName(ai.Name), "The breakeven exit on " + instr.FullName + " was cancelled, so it was placed again at "
						+ Px(want) + ". It can be moved closer, never further away or off." + ShadowNote(), false, "be-back-" + ai.Name);
				return;
			}
			if (be.OrderState == OrderState.PartFilled) return;		// filling now
			if (Math.Abs(be.LimitPrice - want) < tol && be.Quantity == p.Quantity) return;
			if ((now - bt.LastChange).TotalSeconds < 2) return;		// the engine's last change is still on its way
			bool further = side > 0 ? be.LimitPrice > want + tol : be.LimitPrice < want - tol;
			bool byTrader = further && !double.IsNaN(bt.Sent) && Math.Abs(be.LimitPrice - bt.Sent) > tol;
			if (ShadowOnce("bemove-" + key, "move the breakeven exit on " + ai.Name + " " + instr.FullName + " to " + p.Quantity + " limit " + Px(want))) return;
			try
			{
				bt.LastChange = now;
				bt.Sent = want;
				be.LimitPriceChanged = want;
				be.QuantityChanged = p.Quantity;
				ai.Account.Change(new[] { be });
				Log(ai.Name + " <- breakeven exit " + instr.FullName + ": " + p.Quantity + " limit " + Px(want) + (byTrader ? " (dragged further away: put back, it only moves closer)" : ""));
			}
			catch (Exception ex) { Log(ai.Name + " breakeven exit change FAILED: " + ex.Message); }
			if (byTrader && HandTraded(ai))
				RaiseCard(CardSeverity.Warning, ai.Name, "Breakeven exit moved back " + ShortName(ai.Name), "The breakeven exit on " + instr.FullName + " was dragged further away. It only moves closer, so it is back at "
					+ Px(want) + ".", false, "be-moved-" + ai.Name);
		}

		/// <summary>v0.4.19 rule 14: the breakeven exit's own order events.</summary>
		private static void BreakEvenEvent(OrderEventArgs e, Order o, AccountInfo ai)
		{
			string tk = ai.Name + "|" + o.Instrument.FullName;
			BeTrack bt;
			beTracks.TryGetValue(tk, out bt);
			DateTime now = DateTime.Now;
			if (e.OrderState == OrderState.Filled)
			{
				beFills[tk] = new KeyValuePair<int, DateTime>(IsBuy(o.OrderAction) ? -1 : 1, now);
				if (ai.IsLeader) leaderLastEvent = now;
				string what = o.OrderAction + " " + o.Filled + " " + o.Instrument.FullName + " at " + Px(o.AverageFillPrice) + " (limit " + Px(o.LimitPrice) + ")";
				Log(ai.Name + " BREAKEVEN EXIT filled (rule 14): " + what);
				// the trade's other orders go (a resting add or exit would open a new trade); the flat event does the same when it
				// comes after this one
				if (PositionOf(ai.Account, o.Instrument) == null)
				{
					List<Order> left;
					lock (ai.Account.Orders) left = ai.Account.Orders.Where(x => IsWorking(x) && x.Instrument.FullName == o.Instrument.FullName && !IsEngineOrder(x)).ToList();
					if (left.Count > 0) CancelOrders(ai, left, "out at breakeven: the trade's other orders go too");
				}
				if (HandTraded(ai))
					RaiseCard(CardSeverity.Info, ai.Name, "Out at breakeven " + ShortName(ai.Name), "The breakeven exit closed the trade: " + what + "." + ShadowNote(), false, "be-" + ai.Name);
			}
			else if (e.OrderState == OrderState.Rejected)
			{
				if (bt != null) bt.Rejects++;
				int n = bt != null ? bt.Rejects : 1;
				string why = ((e.Comment ?? "").Trim() + (e.Error != ErrorCode.NoError ? " [" + e.Error + "]" : "")).Trim();
				Log(ai.Name + " breakeven exit REJECTED " + o.Instrument.FullName + " limit " + Px(o.LimitPrice) + (why.Length > 0 ? ": " + why : "") + " (" + n + ")");
				RaiseCard(n >= 3 ? CardSeverity.Critical : CardSeverity.Warning, ai.Name, "Breakeven exit rejected " + ShortName(ai.Name),
					"The broker refused the breakeven exit at " + Px(o.LimitPrice) + (why.Length > 0 ? " (" + why + ")" : "") + ". The engine keeps trying; close at breakeven by hand if the price gets there.", n >= 3, "be-reject-" + ai.Name);
			}
			else if (e.OrderState == OrderState.Cancelled)
			{
				if (ourCancels.Remove(OrderKey(o))) return;
				if (bt != null) bt.ForeignCancelAt = now;
				Log(ai.Name + " breakeven exit " + o.Instrument.FullName + " cancelled outside the engine; it comes back in " + StopReplaceSeconds + " s if the trade is still open");
			}
			else if (e.OrderState == OrderState.Accepted || e.OrderState == OrderState.Working)
			{
				if (bt != null) { bt.Rejects = 0; ClearCard("be-reject-" + ai.Name); }
				// a move by the trader is judged at once (further = put back, closer = kept)
				Position p = PositionOf(ai.Account, o.Instrument);
				if (p != null)
				{
					List<Order> w;
					lock (ai.Account.Orders) w = ai.Account.Orders.Where(IsWorking).ToList();
					try { ManageBreakEven(ai, p, w, now); }
					catch (Exception ex) { Log(ai.Name + " breakeven exit error: " + ex.Message); }
				}
			}
		}

		private static void ManageHardStop(AccountInfo ai, Position p, List<Order> working, DateTime now)
		{
			if (p == null || p.MarketPosition == MarketPosition.Flat || p.Quantity <= 0 || ai.Account == null) return;
			Instrument instr = p.Instrument;
			string key = ai.Name + "|" + instr.FullName;
			if (IsMicro(instr) && NoMicroStopsToday())		// v0.4.10
			{
				List<Order> noStop = working.Where(o => o.Name == HardStopTag && o.Instrument.FullName == instr.FullName && noStopCancelled.Add(OrderKey(o))).ToList();
				if (noStop.Count > 0) CancelOrders(ai, noStop, "no MES stops (your rule, until a scale-out plan)");
				stopTracks.Remove(key);
				return;
			}
			int side = p.MarketPosition == MarketPosition.Long ? 1 : -1;
			double tick = instr.MasterInstrument.TickSize;
			double tol = tick > 0 ? tick / 2 : 1e-9;
			bool micro = IsMicro(instr);
			double stopPoints = micro ? MicroStopPoints : HardStopPoints;		// v0.4.17: MES has its own distance (rule 10)
			if (micro) FirstEntry(key, side, p.AveragePrice);		// v0.4.17: remembered the moment the position is first seen
			// v0.4.0: the daily loss limit or the start-balance floor, when its price is closer than the hard stop
			// (v0.4.17: none in MES; its one stop is rule 10)
			string lineKind = "";
			double lp = micro ? double.NaN : RiskLinePrice(ai, p, out lineKind);
			StopTrack st;
			if (!stopTracks.TryGetValue(key, out st) || st.Side != side) { st = new StopTrack { Side = side }; stopTracks[key] = st; }
			// v0.4.7: the full stop is set when the position opens or grows, from its size and the room then. A smaller position
			// (a scale-out, the stop filling in pieces) or the room changing mid-trade leaves it where it is (review 2026-12-02:
			// recomputed for the rest of a part-filled stop it missed the stop-out; a room drop after a losing scale-out pulled a
			// micro's stop from 30 to 15 points, past the price, and the backstop counted that as a stop-out).
			if (stopPoints > 0 && (double.IsNaN(st.FullPrice) || p.Quantity > st.FullQty || stopPoints != st.FullPoints))
			{
				st.FullPrice = HardStopPrice(ai, p);
				st.FullPoints = stopPoints;
				st.FullCapped = false;		// v0.4.9; v0.4.17: an MES stop is never capped by the room
			}
			st.FullQty = p.Quantity;
			double want = stopPoints > 0 ? st.FullPrice : double.NaN;
			if (!double.IsNaN(lp) && (double.IsNaN(want) || (side > 0 ? lp > want + tol : lp < want - tol))) want = lp;
			else lp = double.NaN;
			// v0.4.19 rule 15: once the price has been ProfitLockPoints past the average entry, the stop goes to breakeven (rounded
			// to the safe side) for the rest of the trade; it follows the average with adds and never goes back
			double lockPx = StopPriceAt(instr.MasterInstrument, side, p.AveragePrice, 0);
			if (ProfitLockPoints > 0 && !st.ProfitLocked)
			{
				double lastNow = RiskLast(instr);
				if (!double.IsNaN(lastNow) && !ai.PriceStale && (side > 0 ? lastNow >= p.AveragePrice + ProfitLockPoints : lastNow <= p.AveragePrice - ProfitLockPoints))
				{
					st.ProfitLocked = true;
					Log(key + " STOP TO BREAKEVEN (rule 15): " + (side > 0 ? "long " : "short ") + p.Quantity + " from " + Px(p.AveragePrice) + " reached "
						+ ProfitLockPoints.ToString("0.##") + " points in profit (last " + Px(lastNow) + "); the stop goes to " + Px(lockPx));
					if (HandTraded(ai))
						RaiseCard(CardSeverity.Info, ai.Name, "Stop to breakeven " + ShortName(ai.Name), p.Quantity + " " + instr.FullName + " reached " + ProfitLockPoints.ToString("0.##")
							+ " points in profit, so its stop moved to breakeven " + Px(lockPx) + ". It can be moved closer, never further away or off." + ShadowNote(), false, "lock15-" + ai.Name);
				}
			}
			if (st.ProfitLocked) want = double.IsNaN(want) ? lockPx : (side > 0 ? Math.Max(want, lockPx) : Math.Min(want, lockPx));
			if (double.IsNaN(want)) return;		// hard stop off and no line
			stopAvg[key] = p.AveragePrice;
			stopFull[key] = stopPoints > 0 ? st.FullPrice : double.NaN;
			if (st.FullCapped) stopCapped.Add(key); else stopCapped.Remove(key);		// v0.4.9
			if (!double.IsNaN(st.Tightest)) want = side > 0 ? Math.Max(want, st.Tightest) : Math.Min(want, st.Tightest);
			if (!double.IsNaN(lp) && Math.Abs(want - lp) < tol) { st.LinePrice = lp; st.LineKind = lineKind; }

			// this position's hard stop; one on the wrong side (left from a trade the other way) or a second one goes
			List<Order> mine = working.Where(o => o.Name == HardStopTag && o.Instrument.FullName == instr.FullName && o.Account == ai.Account).ToList();
			List<Order> drop = mine.Where(o => IsBuy(o.OrderAction) == (side > 0)).ToList();
			mine.RemoveAll(o => drop.Contains(o));
			if (mine.Count > 1) { drop.AddRange(mine.Skip(1)); mine = mine.Take(1).ToList(); }
			if (drop.Count > 0) CancelOrders(ai, drop, "hard stop: wrong side or a second one");
			Order hs = mine.FirstOrDefault();

			// dragged closer by the trader: that is the stop now, and it never goes back out
			if (hs != null && hs.OrderState != OrderState.PartFilled && hs.StopPrice > 0 && (side > 0 ? hs.StopPrice > want + tick / 2 : hs.StopPrice < want - tick / 2))
			{
				want = hs.StopPrice;
				st.Sent = hs.StopPrice;		// v0.4.19: the engine's own price now (rule 15 tightening it is not "dragged further away")
			}
			st.Tightest = want;
			// on a line = that line ends the day when it fills; the trader's own tighter stop is a normal stop
			st.Line = !double.IsNaN(st.LinePrice) && Math.Abs(want - st.LinePrice) < tol ? st.LineKind : "";
			stopLine[key] = st.Line;

			// the backstop: price past the stop and the trade still open (no order there, or it has not filled)
			double last = RiskLast(instr);
			bool beyond = !double.IsNaN(last) && !ai.PriceStale && (side > 0 ? last <= want : last >= want);
			KeyValuePair<int, DateTime> sf;
			bool justFilled = stopFills.TryGetValue(key, out sf) && sf.Key == side && (now - sf.Value).TotalSeconds < 5;	// the stop filled; the position is catching up
			if (beyond && !justFilled)
			{
				bool anyStop;		// a hard stop resting or on its way gets BackstopSeconds to fill first (two closes would open a trade the other way)
				lock (ai.Account.Orders) anyStop = ai.Account.Orders.Any(o => o.Name == HardStopTag && o.Instrument.FullName == instr.FullName && IsLive(o));
				if (st.BeyondSince == DateTime.MinValue) st.BeyondSince = now;
				if ((now - st.BeyondSince).TotalSeconds >= (anyStop ? BackstopSeconds : 0)) { Backstop(ai, p, want, last, now, st); return; }
			}
			else st.BeyondSince = DateTime.MinValue;
			if (justFilled) return;

			// a full-size position on a micros-only leader / watched account is being swapped for the micro (the backstop covers it meanwhile)
			if (SelfConverts(ai) && !IsMicro(instr)) return;

			if (hs == null)
			{
				if (beyond) return;
				if ((now - st.LastSubmit).TotalSeconds < (st.Rejects >= 3 ? 30 : 3)) return;		// one on its way, or the broker keeps refusing
				bool onItsWay;
				lock (ai.Account.Orders) onItsWay = ai.Account.Orders.Any(o => o.Name == HardStopTag && o.Instrument.FullName == instr.FullName && IsLive(o) && !IsWorking(o));
				if (onItsWay) return;		// sent, not accepted yet (a slow broker): never a second one
				if (st.ForeignCancelAt != DateTime.MinValue && (now - st.ForeignCancelAt).TotalSeconds < StopReplaceSeconds) return;	// Close may be closing the trade
				bool putBack = st.ForeignCancelAt != DateTime.MinValue;
				st.ForeignCancelAt = DateTime.MinValue;
				st.LastSubmit = now;
				st.Sent = want;
				OrderAction exit = side > 0 ? OrderAction.Sell : OrderAction.BuyToCover;
				Send(ai, instr, exit, OrderType.StopMarket, p.Quantity, 0, want, "", HardStopTag, TimeInForce.Day, Core.Globals.MaxDate,
					HardStopTag + ": " + exit + " " + p.Quantity + " " + instr.FullName + " stop " + Px(want) + " (" + (side > 0 ? "long " : "short ") + p.Quantity + " from " + Px(p.AveragePrice) + ")");
				if (putBack)
					RaiseCard(CardSeverity.Warning, ai.Name, "Hard stop put back " + ShortName(ai.Name), "The hard stop on " + instr.FullName + " was cancelled, so it was placed again at " + Px(want)
						+ ". It can be moved closer, never further away or off." + ShadowNote(), false, "hs-back-" + ai.Name);
				return;
			}
			if (hs.OrderState == OrderState.PartFilled) return;		// filling now
			bool further = side > 0 ? hs.StopPrice < want - tick / 2 : hs.StopPrice > want + tick / 2;
			if (!further && hs.Quantity == p.Quantity) return;
			if ((now - st.LastChange).TotalSeconds < 2) return;		// the engine's last change is still on its way
			bool byTrader = further && !double.IsNaN(st.Sent) && Math.Abs(hs.StopPrice - st.Sent) > tick / 2;
			if (ShadowOnce("hsmove-" + key, "move the hard stop on " + ai.Name + " " + instr.FullName + " to " + p.Quantity + " stop " + Px(want))) return;
			try
			{
				st.LastChange = now;
				st.Sent = want;
				hs.StopPriceChanged = want;
				hs.QuantityChanged = p.Quantity;
				ai.Account.Change(new[] { hs });
				Log(ai.Name + " <- hard stop " + instr.FullName + ": " + p.Quantity + " stop " + Px(want) + (byTrader ? " (dragged further away: put back, it only moves closer)" : ""));
			}
			catch (Exception ex) { Log(ai.Name + " hard stop change FAILED: " + ex.Message); }
			if (byTrader)
				RaiseCard(CardSeverity.Warning, ai.Name, "Hard stop moved back " + ShortName(ai.Name), "The hard stop on " + instr.FullName + " was dragged further away. It only moves closer, so it is back at " + Px(want) + ".", false, "hs-moved-" + ai.Name);
		}

		/// <summary>The price is past the hard stop and the trade is still open: closed at market with NinjaTrader's own
		/// Flatten for that instrument (it also cancels the instrument's orders). A stop-out.</summary>
		private static void Backstop(AccountInfo ai, Position p, double stopPrice, double last, DateTime now, StopTrack st)
		{
			if ((now - st.LastBackstop).TotalSeconds < 3) return;
			st.LastBackstop = now;
			Instrument instr = p.Instrument;
			string what = (p.MarketPosition == MarketPosition.Long ? "long " : "short ") + p.Quantity + " " + instr.FullName + " from " + Px(p.AveragePrice);
			if (ShadowOnce("backstop-" + ai.Name + "-" + instr.FullName, "close " + what + " at market: price " + Px(last) + " is past the hard stop " + Px(stopPrice))) return;
			List<Order> theirs;
			lock (ai.Account.Orders) theirs = ai.Account.Orders.Where(o => IsWorking(o) && o.Instrument.FullName == instr.FullName).ToList();
			foreach (Order o in theirs) ourCancels.Add(OrderKey(o));
			ai.SuppressUntil = now.AddSeconds(5);
			ai.LastEngineOrder = now;
			if (ai.IsLeader) leaderLastEvent = now;
			try
			{
				ai.Account.Flatten(new[] { instr });
				Log(ai.Name + " <- HARD STOP BACKSTOP: closing " + what + " at market (price " + Px(last) + ", stop " + Px(stopPrice) + ")");
			}
			catch (Exception ex)
			{
				Log(ai.Name + " backstop close FAILED: " + ex.Message);
				RaiseCard(CardSeverity.Critical, ai.Name, "Close failed " + ShortName(ai.Name), what + " is past its hard stop and could not be closed (" + ex.Message + "). Close it by hand NOW.", true, "flatfail-" + ai.Name);
				return;
			}
			if (st.Line.Length > 0)
			{
				LineHit(ai, st.Line, "the price reached the stop on the " + LineName(st.Line) + " at " + Px(stopPrice) + " and the stop order had not closed " + what + ", so the engine closed it at market");
				return;
			}
			// v0.3.3: only the full hard stop ends the day (a stop moved closer is an ordinary loss)
			double fullPx;
			if (!stopFull.TryGetValue(ai.Name + "|" + instr.FullName, out fullPx)) fullPx = double.NaN;
			if (FullHardStop(instr, p.MarketPosition == MarketPosition.Long ? 1 : -1, stopPrice, fullPx) && IsMicro(instr))		// v0.4.17 rule 10: no lock
				MicroStopped(ai, "The price reached the MES stop " + Px(stopPrice) + " and the stop order had not closed " + what + ", so the engine closed it at market");
			else if (FullHardStop(instr, p.MarketPosition == MarketPosition.Long ? 1 : -1, stopPrice, fullPx))
				StopOut(ai, "The price reached the hard stop " + Px(stopPrice) + " and the stop order had not closed " + what + ", so the engine closed it at market", AllDoneFor(ai, ai.Name + "|" + instr.FullName));
			else Log(ai.Name + " backstop at a stop closer than the full stop at " + Px(fullPx) + " (" + Px(stopPrice) + "): no stop-out");
		}

		/// <summary>Rule 5: a stop-out (hard stop, its backstop, or the drawdown buffer) ends the day for this account.</summary>
		private static void StopOut(AccountInfo ai, string detail, bool allDone = true)
		{
			Log(ai.Name + " STOPPED OUT: " + detail);
			if (!StopDayAfterStop)
			{
				RaiseCard(CardSeverity.Critical, ai.Name, "Stopped out " + ShortName(ai.Name), detail + ".", false, "stopout-" + ai.Name);
				return;
			}
			DoneForDay(ai, StopDayReason, "Done for today", detail + ". Your rule: done for the day after a stop", allDone);
		}

		/// <summary>Rules 5-7: this account is done for the day (locked until the day roll; the lock can't be cleared by hand),
		/// then rule 8 ends the day for every other account.</summary>
		private static void DoneForDay(AccountInfo ai, string reason, string title, string detail, bool allDone = true)
		{
			if (ai.DayKey.Length == 0 || ai.StopDay == ai.DayKey) return;
			ai.StopDay = ai.DayKey;
			ai.StopDayWhy = reason;
			if (!ai.LockedPassed) ai.LockReason = reason;
			// The trader's other orders (a target that would now open a trade) are cancelled now. Positions are left to the
			// close already on its way (the stop's fill, or the backstop's market order): a second flatten while that one is in
			// flight could open a trade the other way. EnforceLock closes anything still open after its 30 s.
			if (ai.Account != null)
			{
				List<Order> rest;
				lock (ai.Account.Orders) rest = ai.Account.Orders.Where(o => IsWorking(o) && o.Name != HardStopTag).ToList();
				if (rest.Count > 0) CancelOrders(ai, rest, reason);
			}
			ai.LastLockFlatten = DateTime.Now;
			ai.SuppressUntil = DateTime.Now.AddSeconds(5);
			RaiseCard(CardSeverity.Critical, ai.Name, title + " " + ShortName(ai.Name), detail + ". The account is locked until the day rolls at "
				+ DayRollHour + ":00; anything opened on it is closed again, and the lock can't be cleared." + ShadowNote(), true, "stopday-" + ai.Name);
			SaveState();
			if (allDone) AllDone(ai);
			else Log(ai.Name + " is done for today ON ITS OWN: a follower stopped by its own smaller stop (less room than $750) does not end the day for the other accounts");
		}

		/// <summary>v0.4.3: the group rule 8 works within: the account's prop firm (user, 2026-12-01: "each prop firm is
		/// independent"; Tradeify and Take Profit Trader at the time). A firm set up in the window (or a brokerage) by its id,
		/// Take Profit Trader (built in) as one, unknown firms as one.</summary>
		private static string FirmKey(AccountInfo ai)
		{
			return ai.FirmDef != null ? "id:" + ai.FirmDef.Id : "kind:" + ai.Firm;
		}

		/// <summary>Rule 8: one account done for the day ends the day for every account AT THE SAME FIRM (v0.4.3; 2026-11-19:
		/// after each stop the trader moved to the next account within a minute). Other firms trade on under their own rules.
		/// Their resting orders other than hard stops go now; a trade still open on one is closed by the lock check after
		/// 30 s (its own hard stop may be filling right now, and two closes in flight would open a trade the other way).</summary>
		private static void AllDone(AccountInfo src)
		{
			if (!AllDoneOnStop || !RiskOn || src.DayKey.Length == 0) return;
			// v0.4.11 (the trader, 2026-12-03 08:58: "you should not have auto exited me in this last position"): only a trade of
			// the trader's own (the leader, a watched account, or any account when there is no leader) ends the day for the firm.
			// A follower that is done (its own stop, line, or buffer) is done on its own; the leader and the others trade on.
			if (!HandTraded(src))
			{
				Log(src.Name + " is done for today ON ITS OWN (a follower): the leader and the other accounts trade on");
				return;
			}
			// remembered for the day, per firm (state keys allDone.FIRM): an account of that firm that connects later today, or
			// was off its connection just now, is locked the moment the engine sees it (RiskTick -> AllDoneJoin)
			string firm = FirmKey(src), firmName = FirmName(src);
			string why = DonePrefix + ": " + ShortName(src.Name) + " was stopped";
			allDoneByFirm[firm] = new KeyValuePair<string, string>(src.DayKey, why);
			var hit = new List<string>();
			foreach (AccountInfo ai in infos.Values)
			{
				if (ReferenceEquals(ai, src) || FirmKey(ai) != firm || !ai.Connected || ai.Account == null || ai.Excluded || ai.DayKey.Length == 0 || ai.StopDay == ai.DayKey) continue;
				LockForAllDone(ai, why);
				hit.Add(ai.Name);
			}
			Log("ALL DONE for today at " + firmName + ": " + src.Name + " is done (" + src.StopDayWhy + ")" + (hit.Count > 0 ? ", so " + string.Join(", ", hit) + (hit.Count == 1 ? " is" : " are") + " locked too" : "")
				+ "; any " + firmName + " account seen later today is locked too; other firms are not affected");
			RaiseCard(CardSeverity.Critical, "", "All " + firmName + " accounts done for today", ShortName(src.Name) + " is done for the day (" + src.StopDayWhy + "). Your rule: one done = all done, per firm. Every "
				+ firmName + " account is locked until the day rolls at " + DayRollHour + ":00; a trade still open on another " + firmName + " account keeps its own stop and is closed within 30 seconds. Accounts at other firms keep trading under their own rules. These locks can't be cleared."
				+ ShadowNote(), true, "alldone-" + firm);
			SaveState();
		}

		// v0.4.3 rule 8, remembered for the trading day per firm: FirmKey -> (day, why); state keys allDone.FIRM = day|why.
		// v0.4.0-v0.4.2 kept one global day (allDoneDay / allDoneWhy): read once, it belongs to the firm whose accounts carry
		// that lock (see AllDoneJoin), so another firm's accounts are not locked by it.
		private static readonly Dictionary<string, KeyValuePair<string, string>> allDoneByFirm = new Dictionary<string, KeyValuePair<string, string>>(StringComparer.OrdinalIgnoreCase);
		private static string legacyAllDoneDay = "", legacyAllDoneWhy = "";

		/// <summary>Rule 8 on one more account: locked for the day. Orders that could open or add go now; the exits of an open
		/// trade (the opposite side in its instrument, no bigger than the position) stay until the lock check closes it after
		/// 30 s, so the trader's own tighter stop keeps working meanwhile.</summary>
		private static void LockForAllDone(AccountInfo ai, string why)
		{
			ai.StopDay = ai.DayKey;
			ai.StopDayWhy = !string.IsNullOrEmpty(why) ? why : DonePrefix + ": another account was stopped";
			if (!ai.LockedPassed) ai.LockReason = ai.StopDayWhy;
			List<Position> pos;
			lock (ai.Account.Positions) pos = ai.Account.Positions.Where(p => p.MarketPosition != MarketPosition.Flat).ToList();
			List<Order> working;
			lock (ai.Account.Orders) working = ai.Account.Orders.Where(o => IsWorking(o) && o.Name != HardStopTag).ToList();
			List<Order> opening = working.Where(o =>
			{
				Position p = pos.FirstOrDefault(x => x.Instrument.FullName == o.Instrument.FullName);
				if (p == null) return true;
				bool exitSide = p.MarketPosition == MarketPosition.Long ? !IsBuy(o.OrderAction) : IsBuy(o.OrderAction);
				return !exitSide || o.Quantity - o.Filled > p.Quantity;
			}).ToList();
			if (opening.Count > 0) CancelOrders(ai, opening, ai.StopDayWhy);
			ai.LastLockFlatten = DateTime.Now;
		}

		/// <summary>From RiskTick: an account seen on a day every account of ITS firm is done (it connected later, or was off its
		/// connection when the lock went round) is locked too. Another firm's day does not touch it.</summary>
		/// <summary>v0.4.4: the account an all-done lock names ("done for today: NAME was stopped"), when it is on the roster; else null.</summary>
		private static AccountInfo AllDoneSource(string why)
		{
			string pre = DonePrefix + ": ", post = " was stopped";
			if (string.IsNullOrEmpty(why) || !why.StartsWith(pre, StringComparison.Ordinal) || !why.EndsWith(post, StringComparison.Ordinal) || why.Length <= pre.Length + post.Length) return null;
			string name = why.Substring(pre.Length, why.Length - pre.Length - post.Length);
			return infos.Values.FirstOrDefault(a => string.Equals(ShortName(a.Name), name, StringComparison.OrdinalIgnoreCase) || string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
		}

		private static void AllDoneJoin(AccountInfo ai)
		{
			if (ai.DayKey.Length == 0) return;
			// the global day an older build saved: it belongs to the firm of the account that set it off
			if (legacyAllDoneDay.Length > 0)
			{
				if (ai.DayKey != legacyAllDoneDay) { legacyAllDoneDay = ""; legacyAllDoneWhy = ""; }		// a new trading day: nothing left to place
				else
				{
					AccountInfo src = AllDoneSource(legacyAllDoneWhy);
					if (src != null)
					{
						if (!allDoneByFirm.ContainsKey(FirmKey(src)))
							allDoneByFirm[FirmKey(src)] = new KeyValuePair<string, string>(legacyAllDoneDay, legacyAllDoneWhy);
						Log("today's all-done lock (from the older build) belongs to " + FirmName(src) + "; other firms are not affected");
						legacyAllDoneDay = ""; legacyAllDoneWhy = "";
						SaveState();
					}
				}
			}
			// v0.4.4: a lock another firm's account put on this one (builds before v0.4.3 locked every firm; 2026-12-01 12:06 the
			// five Take Profit accounts were locked by a Tradeify account's daily loss limit) is lifted: each firm is independent
			if (ai.StopDay == ai.DayKey)
			{
				AccountInfo src = AllDoneSource(ai.StopDayWhy);
				if (src != null && !ReferenceEquals(src, ai) && FirmKey(src) != FirmKey(ai))
				{
					Log(ai.Name + " UNLOCKED: its lock came from " + src.Name + " at " + FirmName(src) + "; each prop firm has its own rules now");
					if (ai.LockReason == ai.StopDayWhy) ai.LockReason = "";
					ai.StopDay = ""; ai.StopDayWhy = "";
					ClearCard("stopday-" + ai.Name);
					foreach (Card c in cards.Where(c => c.Key == "stopday-" + ai.Name && !c.Acked)) c.Acked = true;
					RaiseCard(CardSeverity.Info, ai.Name, "Unlocked " + ShortName(ai.Name), "Its lock came from " + ShortName(src.Name) + " at " + FirmName(src) + ". Each prop firm has its own rules now, so "
						+ FirmName(ai) + " accounts trade on. Its own hard stop, daily loss limit and floor still apply.", false, "firm-unlock-" + ai.Name);
					SaveState();
				}
			}
			KeyValuePair<string, string> done;
			if (!AllDoneOnStop || ai.StopDay == ai.DayKey || ai.Account == null || !allDoneByFirm.TryGetValue(FirmKey(ai), out done) || done.Key != ai.DayKey) return;
			LockForAllDone(ai, done.Value);
			Log(ai.Name + " locked for today: every " + FirmName(ai) + " account is done (" + done.Value + ")");
			SaveState();
		}

		/// <summary>LoadState / SaveState: the day each firm's accounts are all done (allDone.FIRM = day|why).</summary>
		private static void LoadAllDone()
		{
			string v;
			allDoneByFirm.Clear();
			foreach (var kv in stateRaw)
			{
				if (!kv.Key.StartsWith("allDone.", StringComparison.OrdinalIgnoreCase)) continue;
				string[] parts = (kv.Value ?? "").Split(new[] { '|' }, 2);
				if (parts.Length == 2 && parts[0].Length > 0) allDoneByFirm[kv.Key.Substring("allDone.".Length)] = new KeyValuePair<string, string>(parts[0], parts[1]);
			}
			legacyAllDoneDay = stateRaw.TryGetValue("allDoneDay", out v) ? v : "";
			legacyAllDoneWhy = stateRaw.TryGetValue("allDoneWhy", out v) ? v : "";
		}

		private static void SaveAllDone(Dictionary<string, string> d)
		{
			foreach (string k in d.Keys.Where(x => x.StartsWith("allDone.", StringComparison.OrdinalIgnoreCase)).ToList()) d.Remove(k);
			foreach (var kv in allDoneByFirm) d["allDone." + kv.Key] = kv.Value.Key + "|" + kv.Value.Value;
			// the older build's global day stays on disk only until it is placed or the day has rolled
			if (legacyAllDoneDay.Length > 0) { d["allDoneDay"] = legacyAllDoneDay; d["allDoneWhy"] = legacyAllDoneWhy; }
			else { d.Remove("allDoneDay"); d.Remove("allDoneWhy"); }
		}

		// ================================================================ rules 3 and 4 after the fact
		/// <summary>v0.4.19: a hard stop or breakeven exit (fills = stopFills or beFills) filled under 5 s ago and the position
		/// (signed) is now the other way: the position guard in RiskPositionEvent closes it.</summary>
		private static bool GuardOwns(Dictionary<string, KeyValuePair<int, DateTime>> fills, string key, int signed, DateTime now)
		{
			KeyValuePair<int, DateTime> f;
			return fills.TryGetValue(key, out f) && (now - f.Value).TotalSeconds < 5 && signed * f.Key < 0;
		}

		/// <summary>A position that grew since it was last seen, on an account traded by hand: contracts added at a worse price
		/// than the average entry, or past the size limit, are closed at market ("Trim"). Only the growth is ever cut.</summary>
		private static void CheckGrowth(AccountInfo ai, Position p, DateTime now)
		{
			Instrument instr = p.Instrument;
			if (SelfConverts(ai) && !IsMicro(instr)) return;		// swapped for the micro; the micro position is judged
			string key = ai.Name + "|" + instr.FullName;
			int signed = SignedQty(p);
			double avg = p.AveragePrice;
			PosSnap old;
			if (!posSnaps.TryGetValue(key, out old)) old = new PosSnap();
			if (old.Signed == signed && Math.Abs(old.Avg - avg) < 1e-9) return;
			// v0.4.19: turned around by a hard stop or breakeven exit filling a moment ago: the position guard closes it (one close,
			// not a trim on top); judged here if it is still open after that
			if (GuardOwns(stopFills, key, signed, now) || GuardOwns(beFills, key, signed, now)) return;
			bool trimLive;
			lock (ai.Account.Orders) trimLive = ai.Account.Orders.Any(o => IsLive(o) && o.Name == TrimTag && o.Instrument.FullName == instr.FullName);
			DateTime lt;
			if (trimLive || (lastTrim.TryGetValue(key, out lt) && (now - lt).TotalSeconds < 3)) return;	// judged again once the trim has filled
			posSnaps[key] = new PosSnap { Signed = signed, Avg = avg };
			if (now < ai.SuppressUntil) return;		// the engine just closed this account (a lock, the backstop): that close covers it
			int n = Math.Abs(signed), was = Math.Abs(old.Signed);
			bool sameSide = old.Signed != 0 && Math.Sign(old.Signed) == Math.Sign(signed);
			if (sameSide && n <= was) return;		// smaller: an exit
			int trim = 0;
			string why = "";
			string name = instr.MasterInstrument.Name;
			if (ai.IsLocked)
			{
				// a hotkey or the DOM opened something on a locked account: what was added goes now, not at the next 30 s lock check
				trim = sameSide ? n - was : n;
				why = "the account is locked (" + ai.LockReason + "), so nothing opens on it.";
			}
			else if (!sameSide && Family(instr) == "ES" && EntryHoursRefusal(now).Length > 0)		// v0.4.17 rule 12: a new trade in the closed hours
			{
				trim = n;
				why = "opened " + n + " " + name + ": " + EntryHoursRefusal(now);
			}
			else if (!sameSide && CoolDownRefusal(now, true).Length > 0)		// v0.4.19 rule 13: a new trade in the cool-down after a loss
			{
				trim = n;
				why = "opened " + n + " " + name + ": " + CoolDownRefusal(now);
			}
			else if (sameSide && !IsMicro(instr))		// v0.4.9: a micro may scale in (its one stop moves closer instead)
			{
				int add = n - was;
				double addPrice = (avg * n - old.Avg * was) / add;
				double tol = instr.MasterInstrument.TickSize / 2;
				if (signed > 0 ? addPrice < old.Avg - tol : addPrice > old.Avg + tol)
				{
					trim = add;
					why = "added " + add + " " + name + " at about " + Px(addPrice) + ", worse than the average entry " + Px(old.Avg) + ". Never add to a loser.";
				}
			}
			else if (sameSide)		// v0.4.15: a micro add against the trade keeps ScaleInSpacing from the furthest fill
			{
				int add = n - was;
				double addPrice = (avg * n - old.Avg * was) / add;
				// an add the rules refused at market is held to the exact price; one that passed may have slipped a little
				bool refused = refusedMarket.Any(kv => kv.Key.Instrument.FullName == instr.FullName && IsBuy(kv.Key.OrderAction) == (signed > 0) && (now - kv.Value).TotalSeconds < 30);
				string sp = SpacingRefusal(instr, Math.Sign(signed), old.Avg, addPrice, ScaleFrom(key, old.Avg), null, refused ? 0 : SpacingFillSlack);
				if (sp.Length > 0) { trim = add; why = "added " + add + " " + name + " at about " + Px(addPrice) + ": " + sp; }
			}
			int cap = MaxContracts(ai, instr);
			if (n - trim > cap)
			{
				trim = n - cap;
				why = (why.Length > 0 ? why + " " : "") + n + " " + name + " is over the limit of " + cap + CapWhy(ai, instr) + ".";
			}
			if (sameSide) trim = Math.Min(trim, n - was);		// only what was just added
			// v0.4.15: the furthest entry fill of a micro position (what the spacing rule measures from); only kept contracts count
			if (IsMicro(instr))
			{
				if (!sameSide) SetScaleFrom(key, avg);
				else if (trim < n - was)
				{
					double addPx = (avg * n - old.Avg * was) / (n - was);
					double ext = ScaleFrom(key, old.Avg);
					SetScaleFrom(key, signed > 0 ? Math.Min(ext, addPx) : Math.Max(ext, addPx));
				}
			}
			if (trim <= 0) return;
			// what is judged next is measured from the position the rules allow, not the one just seen: an add that fills in
			// pieces is caught whole, and a trim that fails is tried again
			posSnaps[key] = new PosSnap { Signed = signed - Math.Sign(signed) * trim, Avg = sameSide && trim >= n - was ? old.Avg : avg };
			lastTrim[key] = now;
			if (ai.IsLeader) leaderLastEvent = now;
			if (ai.IsLocked) ai.LastLockFlatten = now;		// the lock's own close waits its 30 s: two closes in flight would open a trade the other way
			Market(ai, instr, signed > 0 ? OrderAction.Sell : OrderAction.BuyToCover, trim, TrimTag, "risk rules: " + why);
			RaiseCard(CardSeverity.Warning, ai.Name, "Trimmed " + trim + " " + name + " " + ShortName(ai.Name), trim + " " + instr.FullName + " closed at market: " + why + ShadowNote(), false, "trim-" + ai.Name);
		}

		/// <summary>Working orders on an account traded by hand, judged again every tick: a resting add below the average entry
		/// (a ladder that became an add once its first order filled) or past the size limit is cancelled. Oldest kept first.</summary>
		private static void ScanOrders(AccountInfo ai, List<Order> working)
		{
			var mine = working.Where(o => !IsEngineOrder(o) && !string.IsNullOrEmpty(o.OrderId) && !riskCancelled.Contains(OrderKey(o)) && !conversions.ContainsKey(OrderKey(o))
				&& !(SelfConverts(ai) && !IsMicro(o.Instrument))).ToList();
			foreach (var g in mine.GroupBy(o => o.Instrument.FullName + "|" + IsBuy(o.OrderAction)))
			{
				Order first = g.First();
				Instrument instr = first.Instrument;
				bool buy = IsBuy(first.OrderAction);
				int dir = buy ? 1 : -1;
				Position p = PositionOf(ai.Account, instr);
				int held = SignedQty(p);
				if (held != 0 && Math.Sign(held) != dir) continue;		// exits (a reversal through one is judged when it is placed)
				int cap = MaxContracts(ai, instr);
				int running = Math.Abs(held);
				double tol = instr.MasterInstrument.TickSize / 2;
				var ocos = new HashSet<string>();
				double furthest = held != 0 && IsMicro(instr) ? ScaleFrom(ai.Name + "|" + instr.FullName, p.AveragePrice) : double.NaN;		// v0.4.15
				var kept = new List<double>();
				foreach (Order o in g.OrderBy(x => x.Time))
				{
					int q = o.Quantity - o.Filled;
					if (q <= 0) continue;
					string why = held == 0 && Family(instr) == "ES" ? EntryHoursRefusal(DateTime.Now) : "";		// v0.4.17 rule 12: a resting entry in the closed hours
					if (held == 0 && why.Length == 0) why = CoolDownRefusal(DateTime.Now);		// v0.4.19 rule 13: or in the cool-down after a loss
					if (held != 0 && !IsMicro(instr))		// v0.4.9: a micro may scale in (judged when it is placed: EntryRefusal)
					{
						double px = o.OrderType == OrderType.Limit || o.OrderType == OrderType.StopLimit ? o.LimitPrice : o.StopPrice;
						if (px > 0 && (dir > 0 ? px < p.AveragePrice - tol : px > p.AveragePrice + tol))
							why = "it would add to a losing trade (" + (dir > 0 ? "long " : "short ") + Math.Abs(held) + " from " + Px(p.AveragePrice) + "). Never add to a loser.";
					}
					else if (held != 0)		// v0.4.15: a micro add against the trade keeps ScaleInSpacing from the furthest fill and the older adds
						why = SpacingRefusal(instr, dir, p.AveragePrice, OrderLevel(o), furthest, kept, 0);
					if (why.Length == 0)
					{
						bool alternative = !string.IsNullOrEmpty(o.Oco) && !ocos.Add(o.Oco);		// OCO entries: only one can fill
						if (!alternative)
						{
							if (running + q > cap)
								why = cap == 0 && FullCap(ai) == 0 ? instr.MasterInstrument.Name + " needs " + MicroBackRoom.ToString("N0") + " of room. Trade the micro."
									: "with it the account could hold " + (running + q) + " " + instr.MasterInstrument.Name + ", and the most right now is " + cap + CapWhy(ai, instr) + ".";
							else running += q;
						}
					}
					if (why.Length > 0) RefuseOrder(ai, o, why);
					else if (held != 0 && IsMicro(instr)) kept.Add(OrderLevel(o));
				}
			}
		}

		// ================================================================ followers: never past their own limit
		/// <summary>How many contracts a copy of an entry may carry to this follower: what closes its opposite position, plus
		/// what its size limit leaves.</summary>
		private static int CopyLimit(AccountInfo f, Instrument instr, OrderAction action)
		{
			int held = SignedQty(PositionOf(f.Account, instr)), dir = IsBuy(action) ? 1 : -1;
			int same = held != 0 && Math.Sign(held) == dir ? Math.Abs(held) : 0;
			int opposite = held != 0 && Math.Sign(held) != dir ? Math.Abs(held) : 0;
			return opposite + Math.Max(0, MaxContracts(f, instr) - same);
		}

		/// <summary>Reconciliation: what a follower should hold, cut to its size limit (a trade already open keeps its size).</summary>
		private static int RiskClampWant(AccountInfo f, Instrument instr, int want, int have)
		{
			if (!RiskOn || want == 0) return want;
			int lim = Math.Max(MaxContracts(f, instr), Math.Sign(have) == Math.Sign(want) ? Math.Abs(have) : 0);
			if (Math.Abs(want) <= lim) return want;
			RiskSay("clamp-" + f.Name + "-" + instr.FullName, f.Name + " follows the leader with " + lim + " " + instr.FullName + " instead of " + Math.Abs(want) + " (its size limit" + CapWhy(f, instr) + ")");
			return Math.Sign(want) * lim;
		}
	}
}
