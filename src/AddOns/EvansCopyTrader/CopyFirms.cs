// EvansCopyTrader v0.2.6 (2026-11-09) — other prop firms and plain brokerage accounts
// v0.2.6: every firm can say (1) its own early-close flatten time for the market's half days, (2) whether its
//         hedging rule looks at the whole product group (ES with NQ, YM, RTY...) or only the same product (ES with
//         MES), and per rule row (3) whether a payout request locks the drawdown at once. The unknown-firm card
//         offers "Add to <firm>" so a funded account with a new name joins its firm in one click. Tradeify Select
//         is updated once in firms.txt with its values (early 10:57, product groups, Flex/Daily lock on payout).
// v0.2.5: Tradeify Select ships built in (seeded into firms.txt once, then editable like any firm):
//         Eval / Flex / Daily rows 25K-150K from help.tradeify.co; rows gained "lock above" (funded
//         drawdown stops at start + 100), "payout %" (Flex: half the profit) and "payout cap".
//
// Take Profit Trader's numbers are built in (CopyEngine.cs). Every other firm is a FirmDef the
// trader fills in once: a name, the account-name prefixes that identify it, and a table of rule
// rows (account type x size) with the same numbers the TPT table has. A brokerage account (the
// trader's own NinjaTrader live account, no prop-firm rules) is a FirmDef with no rows: it is
// copied like any other account and nothing is ever locked on it.
//
// Firms live in Documents\NinjaTrader 8\EvansCopyTrader\firms.txt (key=value, like the rest).
// When an account from an unknown firm connects, a card asks "Set up firm / Brokerage / Later";
// "Set up firm" opens the form in the monitor window. Each account keeps the rule row it uses
// (settings.txt: <account>.ruleKey), guessed from the cash balance when the row's start balance
// makes it obvious, asked otherwise.

#region Using declarations
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NinjaTrader.Cbi;
#endregion

namespace NinjaTrader.NinjaScript.AddOns
{
	/// <summary>One row of a firm's table: an account type at one size, with its numbers.</summary>
	public sealed class FirmRule
	{
		public string Type = "";			// "Eval", "Funded", whatever the firm calls it
		public string SizeLabel = "";		// "50K"
		public double StartBalance;
		public double ProfitTarget;			// 0 = none
		public double MaxDrawdown;
		public bool DrawdownIntraday;		// false = end of day trailing
		public bool DrawdownStopsAtStart = true;
		public double ConsistencyPct;		// 0 = none; 0.49 = a day may be 49% of the target
		public int MaxMinis;				// 0 = no cap
		public bool NewsRestricted;
		public double PayoutSplit;			// 0.8 = 80% to the trader; 0 = no payouts
		public double PayoutBuffer;			// balance that must be reached before a payout; 0 = none
		public double DrawdownLockAbove;	// with DrawdownStopsAtStart: the minimum stops this many dollars above the start (Tradeify funded: 100)
		public double PayoutPct;			// share of the profit one payout may take (Tradeify Flex: 0.5); 0 = all of it
		public double PayoutCap;			// most one payout may be; 0 = no cap
		public bool DrawdownLocksOnPayout;	// a payout request fixes the minimum at start + DrawdownLockAbove at once (Tradeify funded)
		// v0.2.11 payout conditions (any firm; 0 / false = no such condition)
		public double PayoutMin;			// least one payout may be (Tradeify: 250)
		public int PayoutWinDays;			// winning days needed in each payout cycle (Tradeify Flex: 5)
		public double PayoutWinDayMin;		// a day counts as winning at this profit or more (Flex 50K: 150)
		public double PayoutCycleMult;		// one payout at most this many times the profit since the last payout (Tradeify Daily: 2)
		public bool PayoutCyclePositive;	// after the first payout, each cycle must be in profit (Tradeify)

		public string Key { get { return (Type + " " + SizeLabel).Trim(); } }

		public RuleProfile ToProfile()
		{
			return new RuleProfile
			{
				Kind = ProfileKind.Custom, Size = AccountSize.Unknown, StartBalance = StartBalance, ProfitTarget = ProfitTarget, MaxDrawdown = MaxDrawdown,
				DrawdownIntraday = DrawdownIntraday, DrawdownStopsAtStart = DrawdownStopsAtStart, ConsistencyPct = ConsistencyPct, MaxMinis = MaxMinis,
				NewsRestricted = NewsRestricted, PayoutSplit = PayoutSplit, PayoutBuffer = PayoutBuffer,
				DrawdownLockAbove = DrawdownLockAbove, PayoutPct = PayoutPct, PayoutCap = PayoutCap, DrawdownLocksOnPayout = DrawdownLocksOnPayout,
				PayoutMin = PayoutMin, PayoutWinDays = PayoutWinDays, PayoutWinDayMin = PayoutWinDayMin, PayoutCycleMult = PayoutCycleMult, PayoutCyclePositive = PayoutCyclePositive
			};
		}

		public FirmRule Clone() { return (FirmRule)MemberwiseClone(); }
	}

	/// <summary>A firm the trader set up: how to recognize its accounts and the rules they live under.</summary>
	public sealed class FirmDef
	{
		public string Id = Guid.NewGuid().ToString("N").Substring(0, 8);
		public string Name = "";
		public string Prefixes = "";		// comma list; an account whose name starts with one of these belongs to the firm
		public bool Brokerage;				// no rules at all
		public TimeSpan? FlattenTime;		// the firm's own close, or null = the engine's flatten time
		public TimeSpan? EarlyFlattenTime;	// the firm's own close on the market's early-close days, or null = the engine's early flatten time
		public bool HedgeGroups = true;		// hedging = opposite positions anywhere in a product group (ES with NQ...); false = same product only (ES with MES)
		public double Floor;				// brokerage: close everything and lock when the account value touches this; 0 = none
		public List<FirmRule> Rules = new List<FirmRule>();

		public bool Matches(string account)
		{
			string n = (account ?? "").Trim();
			return Prefixes.Split(',').Select(p => p.Trim()).Where(p => p.Length > 0).Any(p => n.StartsWith(p, StringComparison.OrdinalIgnoreCase));
		}

		public FirmDef Clone()
		{
			var c = (FirmDef)MemberwiseClone();
			c.Rules = Rules.Select(r => r.Clone()).ToList();
			return c;
		}
	}

	public static partial class CopyEngine
	{
		private static List<FirmDef> firms = new List<FirmDef>();
		private static string seededFirms = "";		// built-in firms already written to firms.txt (so deleting one sticks)
		private static string FirmsPath { get { return System.IO.Path.Combine(Folder, "firms.txt"); } }

		/// <summary>The monitor window opens the firm form when a card asks for it (argument: the account that triggered it).</summary>
		public static event Action<string> FirmSetupRequested;

		public static List<FirmDef> Firms() { lock (sync) return firms.Select(f => f.Clone()).ToList(); }

		public static void SaveFirm(FirmDef def)
		{
			lock (sync)
			{
				firms.RemoveAll(f => f.Id == def.Id);
				firms.Add(def.Clone());
				SaveFirms();
				Log("firm saved: " + def.Name + " (" + def.Prefixes + ")" + (def.Brokerage ? " brokerage, no rules" : ", " + def.Rules.Count + " rule row(s)"));
				ReapplyFirms();
			}
		}

		public static void DeleteFirm(string id)
		{
			lock (sync)
			{
				FirmDef f = firms.FirstOrDefault(x => x.Id == id);
				if (f == null) return;
				firms.Remove(f);
				SaveFirms();
				Log("firm deleted: " + f.Name);
				ReapplyFirms();
			}
		}

		/// <summary>The trader picked a rule row (or a TPT profile) for an account in the grid.</summary>
		public static void SetRules(string account, string label)
		{
			lock (sync)
			{
				AccountInfo ai;
				if (!infos.TryGetValue(account, out ai)) return;
				// v0.2.12: an unknown account picks "<firm>: <row>" in the Rules dropdown: the account joins that firm (its name
				// prefix is added, as the card's "Add to" button does) and gets that row, in one step.
				if (ai.Firm == Firm.Unknown && label != null && label.Contains(": "))
				{
					int cut = label.IndexOf(": ", StringComparison.Ordinal);
					string firmName = label.Substring(0, cut), rowKey = label.Substring(cut + 2);
					FirmDef target = firms.FirstOrDefault(f => !f.Brokerage && f.Name == firmName);
					if (target == null || !target.Rules.Any(x => x.Key == rowKey)) return;
					AddAccountPrefix(target, account);
					ReapplyFirms();
					foreach (var c in cards.Where(c => c.Key == "firm-" + account && !c.Acked)) c.Acked = true;
					if (ai.Firm != Firm.Custom || ai.FirmDef != target) { Log(account + " could not be moved to " + firmName); return; }
					label = rowKey;		// continue below as an account of that firm
				}
				if (ai.Firm == Firm.TakeProfitTrader)
				{
					string[] parts = (label ?? "").Split(' ');
					if (parts.Length != 2) return;
					ProfileKind k = parts[0] == "PRO" ? ProfileKind.PRO : parts[0] == "PRO+" ? ProfileKind.PROPlus : parts[0] == "PRO+Dev" ? ProfileKind.PROPlusDev : ProfileKind.Test;
					SetProfileLocked(ai, k, SizeFromLabel(parts[1]));
					return;
				}
				if (ai.Firm == Firm.Custom && ai.FirmDef != null)
				{
					FirmRule r = ai.FirmDef.Rules.FirstOrDefault(x => x.Key == label);
					if (r == null) return;
					ai.RuleKey = r.Key;
					ai.Rules = RulesFor(ai);
					ai.EodHigh = double.NaN; ai.Peak = double.NaN; ai.MinBalance = double.NaN;
					foreach (var c in cards.Where(c => c.Key == "rule-" + account && !c.Acked)) c.Acked = true;
					Log(account + " rules = " + ai.FirmDef.Name + " " + r.Key + " (set by the trader)");
					SaveSettings();
				}
			}
		}

		/// <summary>What the Rules dropdown offers for an account.</summary>
		public static List<string> RuleChoices(AccountInfo ai)
		{
			var list = new List<string>();
			if (ai.Firm == Firm.TakeProfitTrader)
			{
				foreach (string k in new[] { "Test", "PRO", "PRO+", "PRO+Dev" })
					for (int i = 1; i < SizeLabels.Length; i++) list.Add(k + " " + SizeLabels[i]);
			}
			else if (ai.Firm == Firm.Custom && ai.FirmDef != null) list.AddRange(ai.FirmDef.Rules.Select(r => r.Key));
			else if (ai.Firm == Firm.Brokerage) list.Add("No rules");
			else
			{
				// v0.2.12: an unknown account can join a firm right here: every row of every firm set up, as "<firm>: <row>".
				list.Add("Unknown firm");
				foreach (FirmDef f in firms.Where(x => !x.Brokerage))
					list.AddRange(f.Rules.Select(r => f.Name + ": " + r.Key));
			}
			return list;
		}

		public static string RuleLabel(AccountInfo ai)
		{
			switch (ai.Firm)
			{
				case Firm.TakeProfitTrader:
					string k = ai.Profile == ProfileKind.PRO ? "PRO" : ai.Profile == ProfileKind.PROPlus ? "PRO+" : ai.Profile == ProfileKind.PROPlusDev ? "PRO+Dev" : ai.Profile == ProfileKind.Test ? "Test" : "?";
					return k + " " + SizeLabel(ai.Size);
				case Firm.Custom: return ai.RuleKey.Length > 0 ? ai.RuleKey : "";
				case Firm.Brokerage: return "No rules";
				default: return "Unknown firm";
			}
		}

		public static string FirmName(AccountInfo ai)
		{
			switch (ai.Firm)
			{
				case Firm.TakeProfitTrader: return "TakeProfit";
				case Firm.Custom: case Firm.Brokerage: return ai.FirmDef != null ? ai.FirmDef.Name : "?";
				default: return "Unknown";
			}
		}

		/// <summary>The flatten time that applies to an account today: the firm's own close, or the engine's. On an
		/// early-close day (the Settings list) the earlier of that and the firm's early close (or the engine's early one).</summary>
		public static TimeSpan FlattenTimeFor(AccountInfo ai)
		{
			TimeSpan normal = ai != null && ai.FirmDef != null && ai.FirmDef.FlattenTime.HasValue ? ai.FirmDef.FlattenTime.Value : FlattenTime;
			if (!IsEarlyCloseDay(DateTime.Now)) return normal;
			TimeSpan early = ai != null && ai.FirmDef != null && ai.FirmDef.EarlyFlattenTime.HasValue ? ai.FirmDef.EarlyFlattenTime.Value : EarlyFlattenTime;
			return early < normal ? early : normal;
		}

		// ---------------------------------------------------------------- resolution
		private static FirmDef CustomFirmFor(string account)
		{
			return firms.FirstOrDefault(f => f.Matches(account));
		}

		/// <summary>Decide which firm an account belongs to and which rule row applies. Safe to call again when firms change.</summary>
		private static void ResolveFirm(AccountInfo ai)
		{
			FirmDef def = CustomFirmFor(ai.Name);
			if (def != null)
			{
				ai.Firm = def.Brokerage ? Firm.Brokerage : Firm.Custom;
				ai.FirmDef = def;
				ai.Profile = def.Brokerage ? ProfileKind.Unknown : ProfileKind.Custom;
				ai.ProfileConfirmed = true;
				if (ai.Firm == Firm.Custom && (ai.RuleKey.Length == 0 || !def.Rules.Any(r => r.Key == ai.RuleKey)))
					ai.RuleKey = "";
			}
			else if (FirmFor(ai.Name) == Firm.TakeProfitTrader || (TestMode && IsTestAccount(ai.Account)))
			{
				ai.FirmDef = null;
				if (ai.Firm != Firm.TakeProfitTrader) { ai.Firm = Firm.TakeProfitTrader; ai.Profile = TestMode ? ProfileKind.Test : GuessProfile(ai.Name); }
				if (TestMode) { ai.Profile = ProfileKind.Test; ai.ProfileConfirmed = true; }
			}
			else
			{
				ai.Firm = Firm.Unknown; ai.FirmDef = null; ai.Profile = ProfileKind.Unknown; ai.RuleKey = "";
			}
			ai.Rules = RulesFor(ai);
			if (ai.Firm != Firm.Unknown)
				foreach (Card c in cards.Where(c => c.Key == "firm-" + ai.Name && !c.Acked)) c.Acked = true;		// the sticky "unknown firm" card is answered
		}

		private static void ReapplyFirms()
		{
			foreach (AccountInfo ai in infos.Values)
			{
				Firm before = ai.Firm;
				ResolveFirm(ai);
				if (ai.Firm != before) { ai.EodHigh = double.NaN; ai.Peak = double.NaN; ai.MinBalance = double.NaN; Log(ai.Name + " now belongs to " + FirmName(ai)); }
				if (ai.Connected) GuessRuleRow(ai);
			}
			SaveSettings();
		}

		/// <summary>Custom firm: pick the rule row from the cash balance when only one row fits; ask when several do.</summary>
		private static void GuessRuleRow(AccountInfo ai)
		{
			if (ai.Firm != Firm.Custom || ai.FirmDef == null || ai.RuleKey.Length > 0 || ai.Account == null) return;
			double cash = ai.Account.Get(AccountItem.CashValue, Currency.UsDollar);
			List<FirmRule> fits = ai.FirmDef.Rules.Where(r => r.StartBalance > 0 && cash >= r.StartBalance * 0.9 && cash <= r.StartBalance * 1.5).ToList();
			if (fits.Count == 0) fits = ai.FirmDef.Rules.Where(r => r.StartBalance == 0).ToList();
			// v0.4.13: until a row is picked, an account whose cash fits only small-drawdown rows (Tradeify 25K) is MES only
			ai.SmallGuess = fits.Count > 0 && fits.All(r => r.MaxDrawdown > 0 && r.MaxDrawdown <= SmallDrawdown);
			if (ai.SmallGuess) Log(ai.Name + " no rule row yet, but every row its cash fits is a small account: MES only until then too");
			if (fits.Count == 1)
			{
				ai.RuleKey = fits[0].Key; ai.Rules = RulesFor(ai);
				Log(ai.Name + " rules guessed from cash " + cash.ToString("N0") + ": " + ai.FirmDef.Name + " " + ai.RuleKey);
				SaveSettings();
				return;
			}
			if (ai.FirmDef.Rules.Count == 0) return;
			var options = (fits.Count > 1 ? fits : ai.FirmDef.Rules).Select(r => r.Key).Distinct().Take(4).ToArray();
			RaiseCard(CardSeverity.Warning, ai.Name, "Which " + ai.FirmDef.Name + " account is " + ShortName(ai.Name) + "?",
				ai.Name + " connected with " + cash.ToString("N0") + " cash. Pick the rules it lives under (or use the Rules dropdown in the window).", true, "rule-" + ai.Name, options);
		}

		/// <summary>An account from a firm the engine does not know: ask once what it is.</summary>
		private static void AskFirm(AccountInfo ai)
		{
			if (ai.Firm != Firm.Unknown || TestMode) return;
			// v0.2.6: a firm's next account type can come with a new name (a funded account after the eval), so the
			// firms already set up are offered first, the one whose prefix shares the most letters with the name first.
			var actions = firms.Where(f => !f.Brokerage && f.Rules.Count > 0)
				.OrderByDescending(f => SharedStart(f, ai.Name)).ThenBy(f => f.Name)
				.Take(2).Select(f => "Add to " + f.Name).ToList();
			actions.Add("Set up firm");
			actions.Add("Brokerage");
			RaiseCard(CardSeverity.Warning, ai.Name, "Unknown firm: " + ai.Name,
				"No rule set matches this account name. Add it to a firm you set up (a funded account can have a new name), set up its firm (rules, close time), or mark it as a plain brokerage account (no rules). Until then it is copied with NO rules.",
				true, "firm-" + ai.Name, actions.ToArray());
		}

		/// <summary>The letters before the digits ("FTDFYSLX" from "FTDFYSLX00002"), added to the firm's prefixes so the firm's next
		/// account with that name is recognized too; the full name when that part is too short to be safe.</summary>
		private static string AddAccountPrefix(FirmDef target, string account)
		{
			string guess = PrefixGuess(account);
			string prefix = guess.Length >= 4 && !guess.Equals(account, StringComparison.OrdinalIgnoreCase) ? guess : account;
			target.Prefixes = string.Join(",", target.Prefixes.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0)
				.Concat(new[] { prefix }).Distinct(StringComparer.OrdinalIgnoreCase));
			SaveFirms();
			Log(account + " added to " + target.Name + " (account names starting with " + prefix + " now belong to it)");
			return prefix;
		}

		/// <summary>How many leading letters the account name shares with the closest of the firm's prefixes.</summary>
		private static int SharedStart(FirmDef f, string account)
		{
			int best = 0;
			string n = account ?? "";
			foreach (string p in f.Prefixes.Split(',').Select(x => x.Trim()))
			{
				int k = 0;
				while (k < p.Length && k < n.Length && char.ToUpperInvariant(p[k]) == char.ToUpperInvariant(n[k])) k++;
				if (k > best) best = k;
			}
			return best;
		}

		/// <summary>Buttons on the firm and rule cards. Called from CardAction.</summary>
		private static bool FirmCardAction(Card c, string action)
		{
			if (c.Key.StartsWith("firm-"))
			{
				string account = c.Key.Substring("firm-".Length);
				if (action.StartsWith("Add to "))
				{
					string firmName = action.Substring("Add to ".Length);
					FirmDef target = firms.FirstOrDefault(f => !f.Brokerage && f.Name == firmName);
					if (target == null) return true;
					AddAccountPrefix(target, account);
					ReapplyFirms();
					c.Acked = true;
					return true;
				}
				if (action == "Brokerage")
				{
					var def = new FirmDef { Name = "Brokerage " + account, Prefixes = account, Brokerage = true };
					firms.Add(def); SaveFirms();
					Log(account + " marked as a brokerage account (no rules)");
					ReapplyFirms();
				}
				else if (action == "Set up firm")
				{
					Action<string> h = FirmSetupRequested;
					if (h != null) { try { h(account); } catch (Exception ex) { Log("firm setup: " + ex.Message); } }
					else RaiseCard(CardSeverity.Info, account, "Open the EvansCopyTrader window", "The firm form lives in the monitor window (Control Center > New > EvansCopyTrader > Settings > Add firm).", false, "firm-open");
					return true;		// keep the card until the firm is saved
				}
				c.Acked = true;
				return true;
			}
			if (c.Key.StartsWith("rule-"))
			{
				string account = c.Key.Substring("rule-".Length);
				AccountInfo ai;
				if (infos.TryGetValue(account, out ai) && ai.FirmDef != null && ai.FirmDef.Rules.Any(r => r.Key == action))
				{
					ai.RuleKey = action; ai.Rules = RulesFor(ai);
					ai.EodHigh = double.NaN; ai.Peak = double.NaN; ai.MinBalance = double.NaN;
					Log(account + " rules = " + ai.FirmDef.Name + " " + action + " (card)");
					SaveSettings();
				}
				c.Acked = true;
				return true;
			}
			return false;
		}

		/// <summary>The part of the name before the digits: "APEX" from "APEX123456".</summary>
		public static string PrefixGuess(string account)
		{
			string n = account ?? "";
			int i = 0;
			while (i < n.Length && !char.IsDigit(n[i])) i++;
			return i > 0 ? n.Substring(0, i).TrimEnd('-', '_', ' ') : n;
		}

		// ---------------------------------------------------------------- built-in firms
		private const string TradeifyUpdate1109 = "tradeify-select-2026-11-09";	// seed marker: the v0.2.6 options were added to the stored Tradeify firm
		private const string TradeifyPayouts1113 = "tradeify-payouts-2026-11-13";	// seed marker: the v0.2.11 payout conditions were added
		private const string TradeifyFunded1113 = "tradeify-funded-names-2026-11-13";	// seed marker: funded account names (FTDFYSL...) added

		/// <summary>Firms whose rules are known well enough to ship. Each is added to firms.txt once; after that the
		/// trader owns it (edit or delete under Settings) and it is not added again.</summary>
		private static void SeedFirms()
		{
			var done = new HashSet<string>(seededFirms.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0));
			bool changed = false;
			if (!done.Contains("tradeify-select"))
			{
				firms.Add(TradeifySelect());
				done.Add("tradeify-select");
				done.Add(TradeifyUpdate1109);		// a fresh seed already carries the 2026-11-09 options
				done.Add(TradeifyPayouts1113);		// and the 2026-11-13 payout conditions
				done.Add(TradeifyFunded1113);		// and the funded account names
				changed = true;
				Log("firm added: Tradeify Select (accounts TDFYSL...) with the help-center rules of 2026-11-09; edit it under Settings");
			}
			if (!done.Contains(TradeifyUpdate1109))
			{
				// v0.2.6, once: the Tradeify Select firm already in firms.txt gets the options this version added. The
				// trader's own numbers are left alone; only the new fields are filled. Deleted firm = nothing to do.
				FirmDef t = firms.FirstOrDefault(f => f.Id == "tradeify1");
				if (t != null)
				{
					if (!t.EarlyFlattenTime.HasValue) t.EarlyFlattenTime = new TimeSpan(10, 57, 0);
					t.HedgeGroups = true;
					foreach (FirmRule row in t.Rules.Where(x => x.Type == "Flex" || x.Type == "Daily")) row.DrawdownLocksOnPayout = true;
					Log("Tradeify Select updated (rule check 2026-11-09): early-close flatten 10:57, hedging counts the whole product group, Flex and Daily lock the drawdown on a payout request");
				}
				done.Add(TradeifyUpdate1109);
				changed = true;
			}
			if (!done.Contains(TradeifyPayouts1113))
			{
				// v0.2.11, once: the stored Tradeify firm gets the payout conditions (only those fields are touched).
				FirmDef t = firms.FirstOrDefault(f => f.Id == "tradeify1");
				if (t != null)
				{
					TradeifyPayoutConditions(t);
					Log("Tradeify Select updated (payout policy read 2026-11-13): $250 minimum payout; Flex needs 5 winning days per cycle (100/150/200/250 by size); Daily pays at most 2x the profit since the last payout; each cycle after the first must be in profit");
				}
				done.Add(TradeifyPayouts1113);
				changed = true;
			}
			if (!done.Contains(TradeifyFunded1113))
			{
				// v0.2.12, once: Tradeify's funded accounts are named FTDFYSLX... (seen 2026-11-13), not TDFYSL...; the stored
				// firm learns the "FTDFYSL" start so funded accounts are recognized without a card.
				FirmDef t = firms.FirstOrDefault(f => f.Id == "tradeify1");
				if (t != null && !t.Prefixes.Split(',').Any(p => p.Trim().Equals("FTDFYSL", StringComparison.OrdinalIgnoreCase)))
				{
					t.Prefixes = string.Join(",", t.Prefixes.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).Concat(new[] { "FTDFYSL" }));
					Log("Tradeify Select updated: funded account names (FTDFYSL...) now belong to it");
				}
				done.Add(TradeifyFunded1113);
				changed = true;
			}
			if (!changed) return;
			seededFirms = string.Join(",", done);
			SaveFirms();
		}

		private static FirmRule TfRow(string type, string size, double start, double target, double dd, bool stops, double lockAbove, double consistency, int minis, double split, double buffer, double payoutPct, double cap, bool locksOnPayout)
		{
			return new FirmRule
			{
				Type = type, SizeLabel = size, StartBalance = start, ProfitTarget = target, MaxDrawdown = dd, DrawdownIntraday = false, DrawdownStopsAtStart = stops,
				DrawdownLockAbove = lockAbove, ConsistencyPct = consistency, MaxMinis = minis, NewsRestricted = false, PayoutSplit = split, PayoutBuffer = buffer, PayoutPct = payoutPct, PayoutCap = cap,
				DrawdownLocksOnPayout = locksOnPayout
			};
		}

		/// <summary>Tradeify Select, help.tradeify.co read 2026-11-05 ("Select Evaluation Accounts", "Select Flex and Select Daily
		/// Payout Policies", "Rules: Trailing Max Drawdowns", "Rules: Consistency Rule", "Rules: Permitted Times to Trade").
		/// Eval: EOD trailing drawdown that never locks, no daily loss limit, best day at most 40% of total profit (50% add-on
		/// exists), 3 trading days minimum, full contract limits. Funded (Flex or Daily, chosen once): EOD drawdown locks at
		/// start + 100 once the EOD balance clears start + drawdown + 100, no consistency rule, 90% split, $250 minimum payout.
		/// Flex: every 5 winning days (day >= 100/150/200/250), up to half the profit per payout, cap 1,250/2,500/3,500/4,500
		/// (bought on or after 2026-09-01). Daily: daily loss limit 500/1,000/1,250/1,750 (not enforced here), balance must
		/// stay above the buffer, up to 2x the profit since the last payout, cap 600/1,250/1,750/2,500. Funded contract limits
		/// start at 1/2/3/3 minis and grow with EOD equity (+1,500: 2/3/4/4; +2,000: 2/4/5/5; +3,000: 8/8; +4,500: 12): raise
		/// "Max minis" by hand when that happens. News trading allowed. Positions closed by 4:45 PM ET (14:45 Mountain);
		/// the trading day runs 6 PM ET to 5 PM ET, the same roll as Take Profit.
		/// Re-checked 2026-11-09 (all numbers above unchanged): holiday half days close at 12:59 PM ET (10:59 Mountain,
		/// flatten 10:57); hedging = opposite positions anywhere in a product group, on one account or across all of
		/// them ("Hedging & Correlated Products", 2026-08-19); a funded drawdown also locks the moment a payout is
		/// requested. The 50K target is 3,000 for accounts bought after Tradeify 3.0 (April 2026).</summary>
		private static FirmDef TradeifySelect()
		{
			var f = new FirmDef { Id = "tradeify1", Name = "Tradeify Select", Prefixes = "TDFYSL,FTDFYSL", FlattenTime = new TimeSpan(14, 43, 0), EarlyFlattenTime = new TimeSpan(10, 57, 0), HedgeGroups = true };
			//              type     size   start   target  dd    stops  lock  cons  minis split buffer  pct  cap   locks on payout
			f.Rules.Add(TfRow("Eval",  "25K",  25000,  1500,  1000, false, 0,   0.40, 1,  0,    0,      0,   0,    false));
			f.Rules.Add(TfRow("Eval",  "50K",  50000,  3000,  2000, false, 0,   0.40, 4,  0,    0,      0,   0,    false));
			f.Rules.Add(TfRow("Eval",  "100K", 100000, 6000,  3000, false, 0,   0.40, 8,  0,    0,      0,   0,    false));
			f.Rules.Add(TfRow("Eval",  "150K", 150000, 9000,  4500, false, 0,   0.40, 12, 0,    0,      0,   0,    false));
			f.Rules.Add(TfRow("Flex",  "25K",  25000,  0,     1000, true,  100, 0,    1,  0.90, 0,      0.5, 1250, true));
			f.Rules.Add(TfRow("Flex",  "50K",  50000,  0,     2000, true,  100, 0,    2,  0.90, 0,      0.5, 2500, true));
			f.Rules.Add(TfRow("Flex",  "100K", 100000, 0,     3000, true,  100, 0,    3,  0.90, 0,      0.5, 3500, true));
			f.Rules.Add(TfRow("Flex",  "150K", 150000, 0,     4500, true,  100, 0,    3,  0.90, 0,      0.5, 4500, true));
			f.Rules.Add(TfRow("Daily", "25K",  25000,  0,     1000, true,  100, 0,    1,  0.90, 26100,  0,   600,  true));
			f.Rules.Add(TfRow("Daily", "50K",  50000,  0,     2000, true,  100, 0,    2,  0.90, 52100,  0,   1250, true));
			f.Rules.Add(TfRow("Daily", "100K", 100000, 0,     2500, true,  100, 0,    3,  0.90, 102600, 0,   1750, true));
			f.Rules.Add(TfRow("Daily", "150K", 150000, 0,     3500, true,  100, 0,    3,  0.90, 153600, 0,   2500, true));
			TradeifyPayoutConditions(f);
			return f;
		}

		/// <summary>Tradeify "Select Flex and Select Daily Payout Policies" (intercom.help/tradeify article 12853966, read
		/// 2026-11-13): minimum payout $250 on both; Flex = 5 winning days per payout cycle, a winning day being at least
		/// 100 / 150 / 200 / 250 (25K / 50K / 100K / 150K), up to 50% of total profit (balance less start) per payout;
		/// Daily = up to 2x the profit since the last payout, never below the buffer; after the first payout each cycle
		/// must show net profit (losses earned back first). The page does not say whether the per-payout cap is before or
		/// after the 90/10 split; its examples speak of the amount requested, so the cap is applied to the request.</summary>
		private static void TradeifyPayoutConditions(FirmDef f)
		{
			foreach (FirmRule row in f.Rules)
			{
				if (row.Type != "Flex" && row.Type != "Daily") continue;
				row.PayoutMin = 250;
				row.PayoutCyclePositive = true;
				if (row.Type == "Flex")
				{
					row.PayoutWinDays = 5;
					row.PayoutWinDayMin = row.SizeLabel == "25K" ? 100 : row.SizeLabel == "50K" ? 150 : row.SizeLabel == "100K" ? 200 : row.SizeLabel == "150K" ? 250 : 150;
				}
				else
					row.PayoutCycleMult = 2;
			}
		}

		// ---------------------------------------------------------------- persistence (firms.txt)
		private static void LoadFirms()
		{
			var d = ReadKv(FirmsPath);
			firms = new List<FirmDef>();
			string v;
			int n;
			if (d.TryGetValue("seeded", out v)) seededFirms = v;
			if (!d.TryGetValue("count", out v) || !int.TryParse(v, out n)) { SeedFirms(); return; }
			for (int i = 0; i < n; i++)
			{
				string p = "firm." + i + ".";
				var f = new FirmDef();
				if (d.TryGetValue(p + "id", out v)) f.Id = v;
				if (d.TryGetValue(p + "name", out v)) f.Name = v;
				if (d.TryGetValue(p + "prefixes", out v)) f.Prefixes = v;
				if (d.TryGetValue(p + "brokerage", out v)) f.Brokerage = v == "1";
				if (d.TryGetValue(p + "flatten", out v) && v.Length > 0) { TimeSpan t; if (TimeSpan.TryParse(v, CultureInfo.InvariantCulture, out t)) f.FlattenTime = t; }
				if (d.TryGetValue(p + "earlyFlatten", out v) && v.Length > 0) { TimeSpan t; if (TimeSpan.TryParse(v, CultureInfo.InvariantCulture, out t)) f.EarlyFlattenTime = t; }
				if (d.TryGetValue(p + "hedgeGroups", out v)) f.HedgeGroups = v != "0";		// absent (older files) = whole group, the stricter reading
				if (d.TryGetValue(p + "floor", out v) && !double.IsNaN(P(v))) f.Floor = P(v);
				int rows;
				if (d.TryGetValue(p + "rows", out v) && int.TryParse(v, out rows))
					for (int r = 0; r < rows; r++)
					{
						string q = p + "row." + r + ".";
						var rule = new FirmRule();
						if (d.TryGetValue(q + "type", out v)) rule.Type = v;
						if (d.TryGetValue(q + "size", out v)) rule.SizeLabel = v;
						if (d.TryGetValue(q + "start", out v)) rule.StartBalance = P(v);
						if (d.TryGetValue(q + "target", out v)) rule.ProfitTarget = P(v);
						if (d.TryGetValue(q + "dd", out v)) rule.MaxDrawdown = P(v);
						if (d.TryGetValue(q + "ddIntraday", out v)) rule.DrawdownIntraday = v == "1";
						if (d.TryGetValue(q + "ddStopsAtStart", out v)) rule.DrawdownStopsAtStart = v == "1";
						if (d.TryGetValue(q + "consistency", out v)) rule.ConsistencyPct = P(v);
						if (d.TryGetValue(q + "minis", out v)) { int m; if (int.TryParse(v, out m)) rule.MaxMinis = m; }
						if (d.TryGetValue(q + "news", out v)) rule.NewsRestricted = v == "1";
						if (d.TryGetValue(q + "payoutSplit", out v)) rule.PayoutSplit = P(v);
						if (d.TryGetValue(q + "payoutBuffer", out v)) rule.PayoutBuffer = P(v);
						if (d.TryGetValue(q + "ddLockAbove", out v)) rule.DrawdownLockAbove = P(v);
						if (d.TryGetValue(q + "payoutPct", out v)) rule.PayoutPct = P(v);
						if (d.TryGetValue(q + "payoutCap", out v)) rule.PayoutCap = P(v);
						if (d.TryGetValue(q + "ddLockOnPayout", out v)) rule.DrawdownLocksOnPayout = v == "1";
						if (d.TryGetValue(q + "payoutMin", out v)) rule.PayoutMin = P(v);
						if (d.TryGetValue(q + "payoutWinDays", out v)) { int wd; if (int.TryParse(v, out wd)) rule.PayoutWinDays = wd; }
						if (d.TryGetValue(q + "payoutWinDayMin", out v)) rule.PayoutWinDayMin = P(v);
						if (d.TryGetValue(q + "payoutCycleMult", out v)) rule.PayoutCycleMult = P(v);
						if (d.TryGetValue(q + "payoutCyclePositive", out v)) rule.PayoutCyclePositive = v == "1";
						f.Rules.Add(rule);
					}
				firms.Add(f);
			}
			if (firms.Count > 0) Log(firms.Count + " firm(s) loaded: " + string.Join(", ", firms.Select(f => f.Name)));
			SeedFirms();
		}

		private static void SaveFirms()
		{
			var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			d["count"] = firms.Count.ToString();
			d["seeded"] = seededFirms;
			for (int i = 0; i < firms.Count; i++)
			{
				FirmDef f = firms[i];
				string p = "firm." + i + ".";
				d[p + "id"] = f.Id; d[p + "name"] = f.Name; d[p + "prefixes"] = f.Prefixes; d[p + "brokerage"] = f.Brokerage ? "1" : "0";
				d[p + "flatten"] = f.FlattenTime.HasValue ? f.FlattenTime.Value.ToString() : "";
				d[p + "earlyFlatten"] = f.EarlyFlattenTime.HasValue ? f.EarlyFlattenTime.Value.ToString() : "";
				d[p + "hedgeGroups"] = f.HedgeGroups ? "1" : "0";
				d[p + "floor"] = F(f.Floor);
				d[p + "rows"] = f.Rules.Count.ToString();
				for (int r = 0; r < f.Rules.Count; r++)
				{
					FirmRule rule = f.Rules[r];
					string q = p + "row." + r + ".";
					d[q + "type"] = rule.Type; d[q + "size"] = rule.SizeLabel; d[q + "start"] = F(rule.StartBalance); d[q + "target"] = F(rule.ProfitTarget);
					d[q + "dd"] = F(rule.MaxDrawdown); d[q + "ddIntraday"] = rule.DrawdownIntraday ? "1" : "0"; d[q + "ddStopsAtStart"] = rule.DrawdownStopsAtStart ? "1" : "0";
					d[q + "consistency"] = F(rule.ConsistencyPct); d[q + "minis"] = rule.MaxMinis.ToString(); d[q + "news"] = rule.NewsRestricted ? "1" : "0";
					d[q + "payoutSplit"] = F(rule.PayoutSplit); d[q + "payoutBuffer"] = F(rule.PayoutBuffer);
					d[q + "ddLockAbove"] = F(rule.DrawdownLockAbove); d[q + "payoutPct"] = F(rule.PayoutPct); d[q + "payoutCap"] = F(rule.PayoutCap);
					d[q + "ddLockOnPayout"] = rule.DrawdownLocksOnPayout ? "1" : "0";
					d[q + "payoutMin"] = F(rule.PayoutMin); d[q + "payoutWinDays"] = rule.PayoutWinDays.ToString();
					d[q + "payoutWinDayMin"] = F(rule.PayoutWinDayMin); d[q + "payoutCycleMult"] = F(rule.PayoutCycleMult);
					d[q + "payoutCyclePositive"] = rule.PayoutCyclePositive ? "1" : "0";
				}
			}
			WriteKv(FirmsPath, d, "EvansCopyTrader firms");
		}
	}
}
