// EvansCopyTrader v0.5.0 (2026-12-15) — engine: roster, rules, cards, log, persistence
// v0.5.0: ALL the trader's own risk rules off (CopyRisk.cs RulesOff), at once, at the trader's word that evening ("remove
//          everything, all the rules ... do it now"). What is left is theirs: an MES position $500 down in open loss closes
//          1 contract, again at every $500 (DescaleTick; ES has no exit rule), and for ES and MES a rising floor: the best
//          closed balance less $1,000, on once that is $1,000 over the start; reaching it closes everything (TrailFloorTick).
//          v0.4.18 is kept in EvansCopyTrader\rollback-v0.4.18.
// v0.4.19: the next allowed MES add level (rule 11) is published every tick for MicroTradeFlags to draw (CopyRisk.cs NextAddLevel).
//          New rules after the 2026-12-15 tilt day (CopyRisk.cs): 13 = a 15-minute cool-down after a losing trade, 14 = a
//          breakeven exit for an MES position of 2+ under water, 15 = the hard stop goes to breakeven once the price has been
//          30 points past the average entry.
// v0.4.18: the evening session is open: no new ES/MES trade only 07:30-08:00 MT and 14:00-16:00 MT (was 14:00 to midnight).
// v0.4.17: the MES plan after the 12-10 blow-up (CopyRisk.cs rules 10-12): one MES stop for the whole position 50 points
//          from the FIRST entry (no lock when it fills, no daily loss line in MES), at most 5 MES, adds against the trade
//          15 points apart, no new ES/MES trade 07:30-08:00 MT or after 14:00 MT; a follower closed while the leader is
//          still in sits out the rest of that trade (the fixer no longer buys liquidated accounts back in).
// v0.4.16: messages (cards): the window's Dismiss / Clear all never wait on the engine (AcknowledgeMany on a worker thread);
//          a warning the trader dismissed stays quiet while it keeps coming back (most are raised every tick, so before,
//          a dismissed one came straight back as a new card); it shows again when more severe, after 10 minutes gone, or
//          the next trading day. Events (each one new) always show.
// v0.4.12: small accounts (firm drawdown $1,000 or less, Tradeify 25K): MES only, $800 stop + daily loss, $200 buffer line, no eval floor
// v0.4.14: no MES stops on 2026-12-08 (the trader: "remove the stop in the MES now")
// v0.4.15: no MES stops from day to day until a scale-out plan; MES adds against the trade 10 points apart (adds in favor free)
// v0.4.13: a small account is MES only at EVERY moment (AccountInfo.MicroOnly itself), also before its rule row is picked
// v0.4.11: rule 8 (one done = all done) only from the leader / a watched account; a follower that is done is done alone
// v0.4.10: in MES nothing stops a low account early: $750 on every account whatever its room, and the drawdown buffer
//         does not close an account that holds only micros (GoMicro); the firm's liquidation is the end. On 2026-12-03
//         only: no MES stops at all (CopyRisk NoMicroStopDay).
// v0.4.9: MES stop = $750 for the whole position on every account (less only where the account can't lose that much
//         before the buffer); scaling in on MES allowed; a follower's own smaller stop ends only its own day (CopyRisk);
//         the buffer stop of a follower ends only its own day too (GoMicro); a one-time unlock of 2026-12-03's locks.
// v0.4.8: MES is MES. The leader's MES stands for ES only when it was SENT in place of ES (Buy/Sell Mkt on the ES chart,
//         a converted ES order, a swapped ES fill), decided when that trade starts and kept until it is over
//         (AccountInfo.MicroAsFull, persisted). Before, it followed micros only, which a room dip can switch on mid-trade:
//         2026-12-03 08:02 the leader's own MES trade became "ES" and two Tradeify followers were fixed into ES.
// v0.4.7: with $1,000+ of room a micro position's hard stop is $750 for the whole position (1 MES = 150 points, 10 MES
//         = 15); under $1,000 it stays 15 points. A fill counts as the full stop by its rounded price (CopyRisk)
// v0.4.6: the size rule counts a micro as a tenth of its full size: 10 MES where 1 ES is allowed (20 with 2), so a full
//         15-point stop on 10 MES is the same $750 as on 1 ES; under $1,000 room still 1 MES (CopyRisk.MaxContracts)
// v0.4.5: settings and state are read with sharing and retries, and a file that could not be read is never written over
//         (12:10:17 the v0.4.4 start lost the state to a read collision and saved over it); a one-time state.repair.txt
//         puts values back at start.
// v0.4.4: (v0.4.3 never compiled: NinjaTrader was closed when it was copied in, and it does not compile on start.)
//         The window's shared brushes are frozen and its styles are per UI thread: reopening the window on another thread
//         threw "Must create DependencySource on same Thread as the DependencyObject" (2026-12-01 12:06). A lock another
//         firm's account put on an account (v0.4.2 locked the five Take Profit accounts at 12:06 for a Tradeify daily loss
//         limit) is lifted, and the older global all-done day goes to the firm of the account that set it off.
// v0.4.3: "one done = all done" works PER PROP FIRM (user: "each prop firm is independent"): an account done for the day
//         locks the other accounts of its own firm only (Tradeify and Take Profit Trader at the time). Remembered per firm
//         (state keys allDone.FIRM); the older global day is placed on the firm whose accounts carry it.
// v0.4.2: a funded account's payout goal is Max by default, the first time the engine sees it with funded rules (judged once
//         per account, settings key NAME.payoutDefaulted, so a goal the trader clears or changes later stays that way).
// v0.4.1: (1) a warning before the Tradeify payout that can move the trader to Elite Live (#3 on one account or #10 in all):
//         a heads-up when the cycle before it starts, a card again when that payout is ready, and a note in the Payout column.
//         (2) freeze protection: the window and chart buttons wait at most a moment for the engine lock (then use the last
//         answer, or say "busy, press again"); card listeners run after the lock is released; the log tail has its own lock;
//         the window's look at the charts gives up after half a second per chart.
// v0.4.0: after the 2026-11-19 tilt day (CopyRisk.cs rules 6-9): a $750 daily loss limit per account (open trade
//         included), a start-balance floor once an account is up $750 (a stop only: ES / MES sizing stays on the firm's level), one
//         account done for the day = every account done, and no way out on a bad day (those locks can't be cleared,
//         looser risk settings wait for the next trading day, shadow / test mode can't be turned on while an account is
//         done). The hard stop moves up to the loss limit's or the floor's price when that is closer.
// v0.3.3: only the FULL hard stop (15 points from the entry or worse) ends the day; a stop the trader moved closer that
//         fills is an ordinary loss.
// v0.3.2: the engine's own price feed is created on a pool thread with no lock held (2026-11-18 deadlock: the feed waited
//         on the chart thread while the chart waited on the engine lock; frozen chart, NinjaTrader hung).
// v0.3.0: RISK RULES from the trader's own trade history (CopyRisk.cs has them and the numbers behind them): a 15-point
//         hard stop on every position (only moves closer, backstopped at market), ES only with 1,000 of room (a flat
//         account under it trades MES; MicroBackRoom is now that number, migrated from 500), never add to a loser,
//         1 contract (2 with 1,800 of room), and done for the day after a stop-out (StopDay lock, not clearable by
//         hand, ends at the day roll; the drawdown buffer stop counts too). "Full size now" needs the full-size room.
// v0.2.14: CANCEL ORDERS button (CopyReplication.CancelOrdersKeepProtection): resting orders cancelled on every account,
//         except the stop / target side of an open trade. Positions untouched.
// v0.2.13: the engine starts WITH NINJATRADER (the add-on starts it when the Control Center opens), not only when the
//         monitor window or a cards chart opens. 2026-11-17 09:54 a workspace change dropped the window, NinjaTrader
//         restarted without it, and no engine ran for the rest of the day: TDFYSL00001 crossed its eval goal
//         with a trade open at ~12:17 and was never closed or locked. After a compile NinjaTrader runs the add-on's
//         Control Center hook again, so the new build starts at once and the old one stops itself (an open window on
//         the old build says so). IsRunning: started, not superseded, first pass done (MicroTradeFlags fails closed
//         without it).
// v0.2.9: the buffer is a STOP again (user: "once we have hit the $200 stop, switch to micros, there is no stop after
//         that, just a blown account"): the account is closed there, then trades micros only, and nothing stops it again.
//         A stopped follower sits out the rest of the leader's trade (SitOut) and joins the next one in MES.
// v0.2.8: micros only CONVERTS (CopyReplication.cs): at the buffer the open trade and working orders moved to MES
//         (undone in v0.2.9); ES orders on a micros-only leader / watched account become MES;
//         micros-only followers get their copies in MES; a micros-only leader's MES stands for ES (followers keep their
//         size). The engine keeps its own price feed for the micros it trades (no MES chart needed for the rules).
// v0.2.7: MICROS ONLY instead of the drawdown lock. At the drawdown buffer (room <= DrawdownBuffer) the account is
//         closed as before, but then it may keep trading micro contracts (MES, MNQ...): full-size orders on it are
//         cancelled the moment they rest, a full-size position on it is closed at market, and it goes back to full
//         size once its room is MicroBackRoom (500) or more and it is flat. 2026-11-09 12:42 a Tradeify eval hit the
//         buffer at 191 of room and could not trade again: "Clear lock" re-locked it the next second because the
//         room was still under the buffer. A drawdown lock saved by an older build loads as micros only. The
//         floor (brokerage), passed, daily-cap and liquidation/rejection locks are unchanged.
// v0.2.6: firm options any firm can use (from the 2026-11-09 Tradeify rule check):
//         - early-close days: a date list in Settings (the market's half days) with an early flatten time; a firm
//           can carry its own (Tradeify: flat by 12:59 PM ET, so 10:57 Mountain). FlattenTimeFor picks it on those days.
//         - hedging scope per firm: "same product" (ES with MES, Take Profit's Rule 6) or "whole product group"
//           (Tradeify: ES, NQ, YM, RTY... are one group, VIX counts the other way). Copies that would hedge are
//           refused, and opposite positions across a firm's accounts (hand trades too) raise a card.
//         - "locks on payout" per rule row: a payout request fixes the minimum at start + lock-above at once
//           (Tradeify funded). The trader marks the request with a right-click on the account's Role.
//         - the unknown-firm card offers "Add to <firm>" (a funded account can come with a new name).
// v0.2.5: Tradeify Select built in (CopyFirms.cs). Rule profiles gained DrawdownLockAbove (funded Tradeify: the
//         minimum stops at start + 100), PayoutPct and PayoutCap; the consistency goal uses the row's percent
//         (best day / percent) instead of the hard-wired "twice the best day"; TPT's $50 payout fee stays TPT-only.
//         Roster: only accounts whose connection is up join it, and an account off its connection for
//         RosterGraceSeconds leaves it (blown accounts, a firm the trader no longer connects to). A "Blown" flag
//         (grid checkbox or the Settings list) keeps an account off the roster and untouched until it connects
//         again with a fresh start balance; then the flag clears itself and the account starts clean.
//         "N engines running" now counts live heartbeats in AppDomain data instead of parsing today's log
//         (the log count showed 2 for 30 s after every reopen, before the old build had ticked its stop).
//         The leader is never defaulted to "the first connected account" any more (2026-11-05 10:14: with the
//         brokerage connection down, a Tradeify eval became the leader); with no leader set, a sticky card asks.
//         The window keeps the saved leader in the dropdown while it is off the roster and asks before a change.
//         "Watch" (grid checkbox, per account): the rules are checked and enforced (drawdown buffer, daily cap,
//         target, flatten time, lock) but the account is never copied to or fixed, so it can be traded by hand.
//         A locked account now stays flat whoever trades it: a position or order found on it after the lock is
//         closed again (at most every 30 s) until the lock is cleared.
//         "Excluded" is gone from the window (2026-11-05 18:16: a hand trade on an excluded account went unseen,
//         against the rule that every connected account is watched). The roles are leader, follower and watch;
//         a saved excluded flag loads as watch; Close in the window now closes and switches to watch. The flag
//         itself stays in the engine (always false) so old settings files still load.
// v0.2.4: a day roll the engine was not running for closes the old day from cash (end-of-day high and best
//         day), and the end-of-day high is never below the day start. 2026-11-05: the floor sat $377 low.
// v0.2.3: stale = feed down or no quote (trade/bid/ask) for StaleSeconds (300), not "no trade for 10 s";
//         cleared cards linger CardLingerSeconds (900) marked "Cleared hh:mm:ss"; a flapping condition reuses its card.
//
// Spec: AI Project\EvansCopyTrader\SPEC.md. This file is the half of the engine that never
// talks to the broker: the roster, the rule engine with Take Profit Trader profiles, cards, the
// log and state persistence. CopyReplication.cs is the other half (copies, chase, reconciliation,
// flatten). Both are one static partial class sharing one lock.
//
// Shadow mode (a setting, on by default) keeps every order path dry: where the spec says "flatten
// and lock", a shadow build locks, logs "SHADOW would ..." and raises the card. Test mode makes
// the roster Sim accounts only, for the Sim101 / Sim201 / Sim301 scenarios.
//
// Everything here is process-wide and static: one engine per NinjaTrader, however many windows
// or charts are open. The window (EvansCopyTrader.cs) only displays what the engine computes.

#region Using declarations
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NinjaTrader.Cbi;
#endregion

namespace NinjaTrader.NinjaScript.AddOns
{
	/// <summary>The prop firm an account belongs to, read from the account name. Each firm has its own rule set.</summary>
	public enum Firm { Unknown, TakeProfitTrader, Custom, Brokerage }
	public enum ProfileKind { Unknown, Test, PRO, PROPlus, PROPlusDev, Custom }
	public enum AccountSize { Unknown, K25, K50, K75, K100, K150 }
	public enum AccountState { Connected, Copying, Paused, Locked, Drifting, Unreachable, Excluded, Micro }
	public enum CardSeverity { Info, Warning, Critical }

	/// <summary>The firm's numbers for one profile and size. Filled from TPT's help center (spec 6.1).</summary>
	public sealed class RuleProfile
	{
		public ProfileKind Kind;
		public AccountSize Size;
		public double StartBalance;		// 25,000 ... ; PRO+ starts at 0
		public double ProfitTarget;		// Test only (0 = none)
		public double MaxDrawdown;		// the trailing drawdown amount
		public bool DrawdownIntraday;	// PRO: intraday incl. unrealized; Test / PRO+: end of day
		public bool DrawdownStopsAtStart;	// trailing stops once the minimum reaches StartBalance
		public double ConsistencyPct;	// Test: 49% of target per day; 0 = no rule
		public int MaxMinis;			// contract cap, minis (micros = x10)
		public bool NewsRestricted;		// PRO-type: flat around FOMC / NFP / CPI
		public double PayoutSplit;		// 0.80 PRO, 0.90 PRO+
		public double PayoutBuffer;		// PRO: StartBalance + MaxDrawdown must be reached first
		public double SoftDailyLoss;	// PRO+ Development only
		public double DrawdownLockAbove;	// with DrawdownStopsAtStart: the minimum stops this far above StartBalance (Tradeify funded: 100)
		public double PayoutPct;		// share of the profit one payout may take (Tradeify Flex: 0.5); 0 = all of it
		public double PayoutCap;		// most one payout may be; 0 = none
		public bool DrawdownLocksOnPayout;	// a payout request fixes the minimum at StartBalance + DrawdownLockAbove at once (Tradeify funded)
		public double PayoutMin;		// v0.2.11: least one payout may be; 0 = none
		public int PayoutWinDays;		// v0.2.11: winning days needed per payout cycle; 0 = none
		public double PayoutWinDayMin;	// v0.2.11: a winning day makes at least this
		public double PayoutCycleMult;	// v0.2.11: one payout at most this many times the profit since the last payout; 0 = no such limit
		public bool PayoutCyclePositive;	// v0.2.11: after the first payout, each cycle must be in profit

		public static readonly double[] Sizes = { 0, 25000, 50000, 75000, 100000, 150000 };
		private static readonly double[] Targets = { 0, 1500, 3000, 4500, 6000, 9000 };
		private static readonly double[] Drawdowns = { 0, 1500, 2000, 2500, 3000, 4500 };
		private static readonly int[] Minis = { 0, 3, 6, 9, 12, 15 };
		private static readonly int[] DevMinis = { 0, 1, 2, 3, 4, 5 };
		private static readonly double[] DevSoftLoss = { 0, 500, 1000, 1250, 1500, 2000 };
		private static readonly double[] DevDrawdowns = { 0, 750, 1250, 1500, 1750, 2250 };

		public static RuleProfile For(ProfileKind kind, AccountSize size)
		{
			int i = (int)size;
			var p = new RuleProfile { Kind = kind, Size = size };
			switch (kind)
			{
				case ProfileKind.Test:
					p.StartBalance = Sizes[i]; p.ProfitTarget = Targets[i]; p.MaxDrawdown = Drawdowns[i];
					p.DrawdownIntraday = false; p.DrawdownStopsAtStart = true; p.ConsistencyPct = 0.49;
					p.MaxMinis = Minis[i]; p.NewsRestricted = false; p.PayoutSplit = 0; p.PayoutBuffer = 0;
					break;
				case ProfileKind.PRO:
					p.StartBalance = Sizes[i]; p.ProfitTarget = 0; p.MaxDrawdown = Drawdowns[i];
					p.DrawdownIntraday = true; p.DrawdownStopsAtStart = true; p.ConsistencyPct = 0;
					p.MaxMinis = Minis[i]; p.NewsRestricted = true; p.PayoutSplit = 0.80;
					p.PayoutBuffer = Sizes[i] + Drawdowns[i];
					break;
				case ProfileKind.PROPlus:
					p.StartBalance = 0; p.ProfitTarget = 0; p.MaxDrawdown = Drawdowns[i];
					p.DrawdownIntraday = false; p.DrawdownStopsAtStart = true; p.ConsistencyPct = 0;
					p.MaxMinis = Minis[i]; p.NewsRestricted = true; p.PayoutSplit = 0.90; p.PayoutBuffer = 0;
					break;
				case ProfileKind.PROPlusDev:
					p.StartBalance = 0; p.ProfitTarget = 0; p.MaxDrawdown = DevDrawdowns[i];
					p.DrawdownIntraday = false; p.DrawdownStopsAtStart = true; p.ConsistencyPct = 0;
					p.MaxMinis = DevMinis[i]; p.NewsRestricted = true; p.PayoutSplit = 0.90; p.PayoutBuffer = 0;
					p.SoftDailyLoss = DevSoftLoss[i];
					break;
				default:
					p.StartBalance = Sizes[i]; p.MaxDrawdown = Drawdowns[i]; p.MaxMinis = Minis[i];
					break;
			}
			return p;
		}
	}

	public sealed class Card
	{
		public int Id;
		public DateTime Time;
		public CardSeverity Severity;
		public string Account;
		public string Title;
		public string Detail;
		public bool Sticky;		// stays until acknowledged
		public bool Acked;
		public string Key;		// cards with the same key replace each other (one per condition)
		public string[] Actions;	// optional buttons; the engine handles them in CardAction by the card's key
		public DateTime ClearedAt = DateTime.MinValue;	// v0.2.3: the condition ended; the card lingers CardLingerSeconds so the trader can still read it
		public bool Cleared { get { return ClearedAt != DateTime.MinValue; } }
	}

	/// <summary>Everything the engine knows about one account. Read by the window; written only by the engine.</summary>
	public sealed class AccountInfo
	{
		public string Name;
		public Account Account;
		public Firm Firm = Firm.Unknown;
		public ProfileKind Profile = ProfileKind.Unknown;
		public bool ProfileConfirmed;		// the trader confirmed Test / PRO (card or dropdown); persisted
		public AccountSize Size = AccountSize.Unknown;
		public FirmDef FirmDef;				// a firm the trader set up (Custom / Brokerage); null for TPT and unknown
		public string RuleKey = "";			// Custom firm: the rule row ("Eval 50K"); persisted
		public string FlattenedDay = "";		// trading day on which this account's flatten-time flatten ran; persisted
		public RuleProfile Rules;
		public bool IsLeader;
		public bool Excluded;
		public bool Watch;					// rules only: checked, enforced and flattened like any account, never copied to or fixed; persisted
		public AccountState State = AccountState.Connected;
		public string StateReason = "";

		// live numbers
		public bool Connected;
		public double Cash, Realized, Unrealized, Value;
		public double ExitCost;			// v0.2.10: what closing every open contract at market would cost (slippage + commission)
		public string PositionText = "flat";
		public int OpenContracts;			// in minis-equivalent x10 (micros count 1)
		public int WorkingOrders;
		public DateTime LastTick = DateTime.MinValue;
		public bool PriceStale;
		public string StaleWhy = "";

		// day and trailing bookkeeping (persisted)
		public string DayKey = "";
		public double DayStart = double.NaN;
		public bool DayStartApprox;
		public double DayPnl;
		public bool DayPnlFresh;				// DayPnl was computed in this engine session (false after a restart; not persisted)
		public double EodHigh = double.NaN;		// Test / PRO+: highest end-of-day balance
		public double Peak = double.NaN;		// PRO: highest intraday value incl. unrealized
		public double MinBalance = double.NaN;	// the liquidation level the engine computes
		public double DrawdownRoom = double.NaN;
		public double TargetRoom = double.NaN;
		public double CapRoom = double.NaN;
		public double DailyCap = double.NaN;
		public double BestDay = double.NaN;		// Test consistency: highest day P&L seen
		public double TotalProfit = double.NaN;
		public double ConsistencyPctActual = double.NaN;
		public double AdjustedTarget = double.NaN;
		public double EffectiveTarget = double.NaN;	// the target the engine actually works to (adjusted when known)
		public double BufferProgress = double.NaN;	// PRO: value - buffer (negative = below)
		public double Withdrawable = double.NaN;
		public double PayoutGoal = double.NaN;
		public double PayoutGoalRoom = double.NaN;
		public bool PayoutRequested;				// a payout was requested (rows that lock on payout fix the minimum from then on); persisted
		// v0.2.11 payout goal and cycle
		public bool PayoutGoalMax;					// goal "Max": the biggest payout the rules allow; persisted (settings)
		public bool PayoutDefaulted;				// v0.4.2: the Max default was judged once (a goal the trader clears later stays cleared); persisted (settings)
		public double PayoutRequest = double.NaN;	// the request the goal needs, before the split
		public double PayoutTakeHome = double.NaN;	// what that request pays the trader
		public double PayoutBalance = double.NaN;	// the balance that request needs under the firm's rules
		public string PayoutStatus = "";			// plain words for the window
		public bool PayoutTodayWins;				// today's P&L (after the exit cost) already makes it a winning day
		public double CycleStart = double.NaN;		// balance the payout cycle started from (funded start, or after the last payout); persisted
		public int CycleWinDays;					// winning days banked this cycle (closed days only); persisted
		public string CycleSkipDay = "";			// the day a payout was paid: it belongs to the old cycle; persisted
		public int PayoutsPaid;						// payouts seen leaving the balance; persisted
		public bool PayoutLocked;					// qualified: closed and locked until the payout leaves the balance; persisted
		public double PayoutLockCash = double.NaN;	// cash once flat after that lock (a drop below it = paid); persisted
		public string PayoutDayStop = "";			// goal balance reached + winning day banked: done for this trading day ("override:<day>" = trader cleared it); persisted
		public double FlatCash = double.NaN, FlatRealized = double.NaN;	// payout seen while flat (not persisted)
		public string FlatDayKey = "";

		// replication bookkeeping (not persisted; truth is re-read from the account)
		public DateTime ConnectedSince = DateTime.Now;
		public DateTime DisconnectedAt = DateTime.MinValue;	// when its connection went down; MinValue while connected
		public DateTime SuppressUntil = DateTime.MinValue;	// the engine just flattened this account; its own events are not copied
		public DateTime LastEngineOrder = DateTime.MinValue;
		public DateTime LastFix = DateTime.MinValue;
		public DateTime LastLockFlatten = DateTime.MinValue;	// last time a locked account was closed again (EnforceLock)
		public DateTime RejectedAt = DateTime.MinValue;
		public DateTime UnprotectedSince = DateTime.MinValue;
		public int FixAttempts, Rejects;
		public string DriftReason = "";

		// locks (persisted)
		public bool LockedPassed, LockedDrawdown;
		public string LockedCapDay = "";
		public string LockReason = "";

		// v0.2.7: micros only (persisted). Set at the drawdown buffer; cleared at MicroBackRoom of room when flat.
		// v0.4.13 (the trader, 2026-12-03: "25k accounts only ever trade micros, they can never ever trade the minis, the ES"):
		// a small account (SmallForced) is micros only at every moment, whatever was stored or cleared, so no tick, lock,
		// reset or not-yet-picked rule row leaves a moment where a copy could go out as ES.
		private bool microOnly;
		public bool MicroOnly { get { return microOnly || SmallForced; } set { microOnly = value; } }
		public bool SmallGuess;			// v0.4.13: no rule row picked yet, and every row its cash fits has a small drawdown (GuessRuleRow)
		/// <summary>v0.4.13: a firm drawdown of CopyEngine.SmallDrawdown ($1,000) or less (Tradeify 25K); before a rule row is
		/// picked, SmallGuess.</summary>
		public bool SmallForced { get { return !CopyEngine.RulesOff && (Rules != null ? Rules.MaxDrawdown > 0 && Rules.MaxDrawdown <= CopyEngine.SmallDrawdown : SmallGuess); } }	// v0.5.0: off with the rules
		public readonly HashSet<string> MicroAsFull = new HashSet<string>(StringComparer.OrdinalIgnoreCase);	// v0.4.8: micros (FullName) this account holds IN PLACE OF full size, sent from the full-size chart; persisted
		public bool SitOut;				// v0.2.9: a follower stopped at the buffer sits out the leader's trade; cleared when the leader is flat (persisted)
		public DateTime LastMicroClose = DateTime.MinValue;	// last full-size close on a micros-only account (not persisted)
		public string StopDay = "";		// v0.3.0: trading day a stop-out ended (done for the day; not clearable by hand); persisted
		public string StopDayWhy = "";		// v0.4.0: which rule ended it (stopped out, daily loss limit, floor, another account); persisted
		public bool FloorArmed;			// v0.4.0: up FloorArmProfit at some point: the start balance is the floor; persisted
		public double FloorStart = double.NaN;	// v0.4.0: the start balance it was armed at (a changed rule row = judged again); persisted as floorArmed=<start>
		public bool FloorKnown;			// v0.4.0: this build has judged the account's floor once (an older end-of-day high counts only then); floorArmed key on disk
		public DateTime FlatSince = DateTime.MinValue;	// v0.4.0: flat since (cash moves are judged once the last trade has settled); not persisted
		public double MoveCash = double.NaN, MoveRealized = double.NaN;	// v0.4.0: cash and realized at the last settled flat tick
		public string MoveDay = "";
		public double PersonalFloor = double.NaN;	// v0.4.0: the start-balance floor while armed
		public double RiskFloor = double.NaN;		// v0.4.0: the higher of the firm's minimum and the start-balance floor (the room rules measure from it)
		public double RiskRoom = double.NaN;		// v0.4.0: value above RiskFloor

		public bool IsLocked { get { return LockedPassed || LockedDrawdown || (LockedCapDay.Length > 0 && LockedCapDay == DayKey) || PayoutLocked || (PayoutDayStop.Length > 0 && PayoutDayStop == DayKey)
			|| (StopDay.Length > 0 && StopDay == DayKey); } }
	}

	public static partial class CopyEngine
	{
		public const string Version = "0.5.0";

		// ---- settings (spec 14) ----
		public static int DayRollHour = 16;				// chart/machine time, Mountain
		public static TimeSpan FlattenTime = new TimeSpan(14, 53, 0);
		// v0.2.6: the market's early-close days (trading-day keys, yyyy-MM-dd) and the flatten time on them for firms
		// without their own. Swapped whole on change, so the window can read it without the lock. Default: the rest
		// of 2026 (Thanksgiving, the day after, Christmas Eve); the trader adds the next year's from the firm's notice.
		private static HashSet<string> earlyCloseDays = new HashSet<string> { "2026-11-26", "2026-11-27", "2026-12-24" };
		public static TimeSpan EarlyFlattenTime = new TimeSpan(10, 55, 0);
		public static double DrawdownBuffer = 200;		// v0.2.7: at this room the account is closed and goes micros only
		private static readonly HashSet<string> smallNoted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);	// v0.4.13: small-account note logged this engine start
		public static double MicroBackRoom = 1000;		// v0.3.0: the room full size (ES) needs: under it a flat account trades micros only, at it (flat) back to full size (v0.2.7: 500)
		public static double WarnDollars = 300;
		public static int PassTicksValue = 2;			// in dollars-equivalent handled by PassDollars below
		public static double PassDollars = 2.5;			// extra on top of the exit cost below
		// v0.2.10: the pass exit is a market order, so it fills at the bid / ask (often a tick under the last price the
		// value is computed from) and pays commission. On 2026-11-13 the old $2.50 margin closed TDFYSL00002 twice
		// just under its goal (exits cost 15.37 per ES contract: 1 tick + 2.87 commission). The pass now waits until the
		// value LESS the exit cost of every open contract (PassSlipTicks ticks + commission) clears the goal.
		public static int PassSlipTicks = 2;
		public static double ExitCommissionFull = 3.00;	// per contract, one side (Tradeify ES measured 2.87)
		public static double ExitCommissionMicro = 1.00;
		public static double CapDollarsShort = 3.75;	// 3 MES ticks
		// v0.2.3: "stale" means the price feed is down or no quote (trade, bid or ask) for this long. Overnight MES
		// can go well over 10 s without a trade, which raised "Price feed stale" every few minutes on 2026-11-02.
		public static double StaleSeconds = 300;
		public static double CardLingerSeconds = 900;	// a cleared, unacknowledged card stays visible this long (0 = vanish at once)
		public static string AccountFilter = "";		// comma list of name fragments; empty = all

		public static readonly string Folder = Path.Combine(Core.Globals.UserDataDir, "EvansCopyTrader");
		private static readonly object sync = new object();
		private static readonly Dictionary<string, AccountInfo> infos = new Dictionary<string, AccountInfo>(StringComparer.OrdinalIgnoreCase);
		private static readonly List<Card> cards = new List<Card>();
		private static readonly List<string> logTail = new List<string>();
		private static Timer timer;
		private static int refCount;
		private static int nextCardId = 1;
		private static volatile string leaderName = "";		// v0.4.1 volatile: the window reads it without the engine lock
		private static DateTime lastPersist = DateTime.MinValue;
		private static bool started, superseded, noLeaderAsked;
		private static volatile bool firstPassDone;		// the first full tick has run (roster read, micros-only list built)
		// Each compile loads a new copy of this class while windows built on the old copy keep the old one
		// alive. The newest engine writes its token into AppDomain data (shared across assemblies); an
		// engine whose token is no longer there stops itself, so only one engine ever runs.
		private const string TokenSlot = "EvansCopyTrader.EngineToken";
		private const string HeartbeatSlot = "EvansCopyTrader.Heartbeats";	// Dictionary<string, DateTime>: build token -> last tick, shared by every build in this process
		private static readonly string myToken = Guid.NewGuid().ToString("N");

		public static event Action Updated;		// raised on the timer thread after each pass
		public static event Action<Card> CardRaised;	// a NEW card (not an update of an existing one); chart clients play sounds on it

		// ================================================================ lifecycle
		public static void AddRef()
		{
			AddRef("window");
		}

		/// <summary>Starts the engine if this build's engine is not running yet. 'by' only names the starter in the log:
		/// "NinjaTrader" (the add-on, when the Control Center opens or after a compile), "window", "cards chart".</summary>
		public static void AddRef(string by)
		{
			// v0.4.1: called on a chart's or the Control Center's thread. Busy for 2 s = the engine is running already (it holds
			// the lock), so there is nothing to start: give up rather than freeze that window.
			if (!Monitor.TryEnter(sync, 2000)) { Log("start request from " + (by ?? "?") + " skipped: the engine is busy, so it is running"); return; }
			try
			{
				refCount++;
				if (started) return;
				started = true;
				startedBy = by ?? "";
				Directory.CreateDirectory(Folder);
				MigrateFile("settings.txt", SettingsPath);
				MigrateFile("state.txt", StatePath);
				LoadSettings();
				LoadFirms();
				LoadState();
				AppDomain.CurrentDomain.SetData(TokenSlot, myToken);
				Heartbeat(true);
				Log("engine start v" + Version + (ShadowMode ? " SHADOW MODE (no orders)" : " LIVE") + (TestMode ? " TEST MODE (Sim accounts)" : "") + " (build " + myToken.Substring(0, 6) + ", started by " + startedBy + ")");
				timer = new Timer(_ => Tick(), null, 1000, 1000);
			}
			finally { Monitor.Exit(sync); }
		}

		public static void Release()
		{
			// v0.4.1: only a count (the engine keeps running while NinjaTrader runs); never a long wait on a window's thread
			if (!Monitor.TryEnter(sync, 500)) return;
			try { refCount = Math.Max(0, refCount - 1); }
			finally { Monitor.Exit(sync); }
		}

		public static string LeaderName { get { return leaderName; } }

		public static void SetLeader(string name)
		{
			lock (sync)
			{
				AccountInfo ai;
				if (infos.TryGetValue(name, out ai) && leaderName.Length > 0 && !string.Equals(leaderName, name, StringComparison.OrdinalIgnoreCase)
					&& infos.Values.Any(x => !x.Excluded && x.Connected && x.Account != null && HasPositionOrOrders(x.Account)))
				{
					RaiseCard(CardSeverity.Warning, "", "Leader not changed", "Change the leader when every account is flat with no working orders.", false, "leader-refused");
					return;
				}
				leaderName = name;
				sets.Clear(); pendingExits.Clear(); flatChecks.Clear();
				foreach (var x in infos.Values) x.IsLeader = string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase);
				foreach (Card c in cards.Where(c => c.Key == "no-leader" && !c.Acked)) c.Acked = true;
				Log("leader = " + name + " (set in the window)");
				SaveSettings();
			}
		}

		/// <summary>Read from the account itself, not the once-a-second numbers: a position that filled a moment ago counts.</summary>
		private static bool HasPositionOrOrders(Account a)
		{
			lock (a.Positions) if (a.Positions.Any(p => p.MarketPosition != MarketPosition.Flat)) return true;
			lock (a.Orders) return a.Orders.Any(o => o.OrderState == OrderState.Working || o.OrderState == OrderState.Accepted || o.OrderState == OrderState.PartFilled);
		}

		// v0.4.1 freeze protection: the window and the chart indicators read the engine on their own UI threads several times a
		// second. They wait at most UiWaitMs for the engine lock and then use the last answer, so a busy (or stuck) engine can
		// never freeze a chart or the window (2026-11-18: a chart waited forever on the lock and froze).
		public static int UiWaitMs = 250;
		private static List<AccountInfo> lastSnapshot = new List<AccountInfo>();
		private static List<Card> lastCardsAll = new List<Card>(), lastCardsOpen = new List<Card>();
		private static int lastUnacked;

		public static List<AccountInfo> Snapshot()
		{
			if (!Monitor.TryEnter(sync, UiWaitMs)) return lastSnapshot;
			try { lastSnapshot = infos.Values.OrderBy(a => a.Name).ToList(); return lastSnapshot; }
			finally { Monitor.Exit(sync); }
		}

		public static List<Card> Cards(bool unackedOnly)
		{
			DateTime now = DateTime.Now;
			if (!Monitor.TryEnter(sync, UiWaitMs)) return unackedOnly ? lastCardsOpen : lastCardsAll;
			try
			{
				List<Card> list = cards.Where(c => !unackedOnly || Visible(c, now)).OrderByDescending(c => c.Time).ToList();
				if (unackedOnly) lastCardsOpen = list; else lastCardsAll = list;
				return list;
			}
			finally { Monitor.Exit(sync); }
		}

		public static int UnackedCount
		{
			get
			{
				DateTime now = DateTime.Now;
				if (!Monitor.TryEnter(sync, UiWaitMs)) return lastUnacked;
				try { lastUnacked = cards.Count(c => Visible(c, now)); return lastUnacked; }
				finally { Monitor.Exit(sync); }
			}
		}

		/// <summary>Not acknowledged, and either still active or cleared less than CardLingerSeconds ago.</summary>
		private static bool Visible(Card c, DateTime now)
		{
			return !c.Acked && (!c.Cleared || (now - c.ClearedAt).TotalSeconds < CardLingerSeconds);
		}

		public static void Acknowledge(int id)
		{
			// v0.4.1: a click on a chart or the window: busy = the card stays (click it again), never a frozen chart
			if (!Monitor.TryEnter(sync, 1000)) { Log("ack card " + id + " skipped: the engine was busy; click it again"); return; }
			try
			{
				Card c = cards.FirstOrDefault(x => x.Id == id);
				if (c == null) return;
				AckCard(c, DateTime.Now);
				Log("ack card " + id + " " + c.Title);
			}
			finally { Monitor.Exit(sync); }
		}

		public static void AcknowledgeAll()
		{
			if (!Monitor.TryEnter(sync, 1000)) { Log("ack all skipped: the engine was busy; click it again"); return; }
			try { DateTime now = DateTime.Now; foreach (var c in cards) if (!c.Acked) AckCard(c, now); }
			finally { Monitor.Exit(sync); }
		}

		/// <summary>v0.4.16: the window's Dismiss and Clear all. Runs on a worker thread and waits for the engine as long as it
		/// takes, so the window never waits (it hides the cards itself at once).</summary>
		public static void AcknowledgeMany(int[] ids)
		{
			if (ids == null || ids.Length == 0) return;
			lock (sync)
			{
				var wanted = new HashSet<int>(ids);
				DateTime now = DateTime.Now;
				int n = 0;
				foreach (Card c in cards.Where(x => wanted.Contains(x.Id) && !x.Acked).ToList()) { AckCard(c, now); n++; }
				if (n > 0) Log("messages cleared by the trader: " + n);
			}
		}

		// v0.4.16: a warning the trader dismissed stays quiet while it keeps coming back. Most warnings are raised on every
		// tick, so before, a dismissed one came straight back as a new card ("Near the firm's liquidation level" also flips
		// on and off by a few dollars). It shows again when it comes back MORE severe, after it has stayed away
		// QuietAfterClearMinutes, or on the next trading day. Only conditions (keys the engine raises with Warn or clears with
		// ClearCard) go quiet; events (each one new, like a refused order) always show. Questions (cards with buttons) never.
		public static double QuietAfterClearMinutes = 10;
		private sealed class QuietKey { public CardSeverity Severity; public string Day; public DateTime ClearSince; }
		private static readonly Dictionary<string, QuietKey> quietKeys = new Dictionary<string, QuietKey>();
		private static readonly HashSet<string> conditionKeys = new HashSet<string>();

		/// <summary>The trader acknowledged this card (inside the engine lock).</summary>
		private static void AckCard(Card c, DateTime now)
		{
			c.Acked = true;
			if (c.Key == null || c.Actions != null || !conditionKeys.Contains(c.Key)) return;
			QuietKey q;
			if (!quietKeys.TryGetValue(c.Key, out q) || c.Severity > q.Severity) quietKeys[c.Key] = q = new QuietKey { Severity = c.Severity };
			q.Day = DayKeyFor(now);
			q.ClearSince = c.Cleared ? c.ClearedAt : DateTime.MinValue;
		}

		/// <summary>True = this condition was dismissed and is still quiet: no card (inside the engine lock).</summary>
		private static bool QuietNow(string key, CardSeverity sev, DateTime now)
		{
			QuietKey q;
			if (key == null || !quietKeys.TryGetValue(key, out q)) return false;
			if (q.Day != DayKeyFor(now) || sev > q.Severity || (q.ClearSince != DateTime.MinValue && (now - q.ClearSince).TotalMinutes >= QuietAfterClearMinutes))
			{
				quietKeys.Remove(key);
				return false;
			}
			q.ClearSince = DateTime.MinValue;		// back on: quiet while it lasts
			return true;
		}

		/// <summary>Every build of the engine in this NinjaTrader process writes its last tick time under its token into
		/// AppDomain data (a plain Dictionary, so builds from different assemblies share it). A build that stops removes
		/// itself; one that died without saying so ages out after a few seconds.</summary>
		private static Dictionary<string, DateTime> Heartbeats()
		{
			var d = AppDomain.CurrentDomain.GetData(HeartbeatSlot) as Dictionary<string, DateTime>;
			if (d == null) { d = new Dictionary<string, DateTime>(); AppDomain.CurrentDomain.SetData(HeartbeatSlot, d); }
			return d;
		}

		private static void Heartbeat(bool alive)
		{
			try
			{
				var d = Heartbeats();
				lock (d) { if (alive) d[myToken] = DateTime.Now; else d.Remove(myToken); }
			}
			catch { }
		}

		/// <summary>How many engine builds ticked in the last five seconds. Exact as soon as a superseded build has ticked once more.</summary>
		public static int EnginesAlive()
		{
			try
			{
				var d = Heartbeats();
				DateTime now = DateTime.Now;
				lock (d) return Math.Max(1, d.Values.Count(t => (now - t).TotalSeconds < 5));
			}
			catch { return 1; }
		}

		public static List<string> LogTail()
		{
			lock (logTail) return logTail.ToList();		// v0.4.1: the log's own lock (Log writes under it), not the engine lock
		}

		public static void SetProfile(string account, ProfileKind kind, AccountSize size)
		{
			lock (sync)
			{
				AccountInfo ai;
				if (!infos.TryGetValue(account, out ai)) return;
				SetProfileLocked(ai, kind, size);
			}
		}

		private static void SetProfileLocked(AccountInfo ai, ProfileKind kind, AccountSize size)
		{
			string account = ai.Name;
			{
				bool profileChanged = ai.Profile != kind;
				ai.Profile = kind; ai.Size = size;
				if (kind != ProfileKind.Unknown) ai.ProfileConfirmed = true;
				ai.Rules = RulesFor(ai);
				// trailing bookkeeping restarts when the profile changes
				if (profileChanged) { ai.EodHigh = double.NaN; ai.Peak = double.NaN; ai.MinBalance = double.NaN; }
				foreach (var c in cards.Where(c => c.Key == "profile-" + account && !c.Acked)) c.Acked = true;
				Log(account + " profile " + kind + " " + size + " (set by the trader)");
				SaveSettings();
			}
		}

		public static void UpdateSettings(double drawdownBuffer, double warnDollars, TimeSpan flattenTime, string filter)
		{
			lock (sync)
			{
				DrawdownBuffer = drawdownBuffer;
				WarnDollars = warnDollars;
				FlattenTime = flattenTime;
				// v0.4.0 rule 9: the filter can drop an account from the engine (no hard stop, no lock), so not while one is done for the day
				if (AnyDoneToday() && !string.Equals((filter ?? "").Trim(), AccountFilter.Trim(), StringComparison.OrdinalIgnoreCase))
					Log("account filter NOT changed: an account is done for the day (try after the day rolls)");
				else AccountFilter = filter ?? "";
				Log("settings: buffer " + DrawdownBuffer + ", warn " + WarnDollars + ", flatten " + FlattenTime + ", filter '" + AccountFilter + "'");
				SaveSettings();
			}
		}

		// ---- micros only (v0.2.7) ----
		/// <summary>Settings: the room at which a micros-only account goes back to full size (once flat).</summary>
		public static void UpdateMicroSettings(double backRoom)
		{
			lock (sync)
			{
				MicroBackRoom = backRoom;
				Log("settings: micros only at room " + DrawdownBuffer + ", full size again at room " + MicroBackRoom);
				SaveSettings();
			}
		}

		public static bool IsMicroOnly(string account)
		{
			lock (sync)
			{
				AccountInfo ai;
				return account != null && infos.TryGetValue(account, out ai) && ai.MicroOnly;
			}
		}

		/// <summary>Right-click "Full size now": ends micros only by hand (an engine floor that is wrong, say). Refused
		/// while the room is at or under the buffer, because the next check would switch it straight back and close
		/// what is open. Returns "" when done, or why not.</summary>
		public static string EndMicroOnly(string account)
		{
			lock (sync)
			{
				AccountInfo ai;
				if (account == null || !infos.TryGetValue(account, out ai) || !ai.MicroOnly) return "";
				if (ai.SmallForced)		// v0.4.12, v0.4.13
					return "This is a small account (" + (ai.Rules != null ? ai.Rules.MaxDrawdown.ToString("N0") + " drawdown" : "25K") + "), so it trades MES only, always (your rule: 25K accounts never trade ES).";
				if (!double.IsNaN(ai.DrawdownRoom) && ai.DrawdownRoom <= DrawdownBuffer)
					return "The room is " + ai.DrawdownRoom.ToString("N0") + ", at or under the drawdown buffer of " + DrawdownBuffer.ToString("N0")
						+ ". The engine would switch it straight back to micros only and close what is open.";
				// v0.3.0: the room rule. Under it a flat account goes straight back to micros only. v0.4.0: measured from the
				// start-balance floor when that is higher.
				double room = RoomForSize(ai);
				if (!double.IsNaN(room) && room < MicroBackRoom)
					return "The room" + FloorNote(ai) + " is " + room.ToString("N0") + ". Full size needs " + MicroBackRoom.ToString("N0")
						+ " of room, so one full hard stop can't end the account (your rule). It goes back to full size by itself once flat with that much room.";
				EndMicro(ai, "ended by the trader at room " + (double.IsNaN(room) ? "?" : room.ToString("N0")));
				return "";
			}
		}

		// Read by chart indicators on the render thread, so no lock: rebuilt whole at the end of every tick.
		private static volatile Dictionary<string, double> microRooms = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
		// v0.4.1: the same for the locked accounts (rebuilt whole every tick, read without the lock)
		private static volatile Dictionary<string, Account> lockedNow = new Dictionary<string, Account>(StringComparer.OrdinalIgnoreCase);

		/// <summary>For charts: is this account micros only right now, and its room (NaN when unknown).</summary>
		public static bool MicroOnlyRoom(string account, out double room)
		{
			room = double.NaN;
			Dictionary<string, double> d = microRooms;
			return account != null && d.TryGetValue(account, out room);
		}

		// ---- early-close days (v0.2.6) ----
		public static string EarlyCloseDaysText { get { return string.Join(", ", earlyCloseDays.OrderBy(d => d, StringComparer.Ordinal)); } }

		/// <summary>Is this trading day on the early-close list? (Uses the trading-day key, so after the 16:00 roll it is tomorrow.)</summary>
		public static bool IsEarlyCloseDay(DateTime now) { return earlyCloseDays.Contains(DayKeyFor(now)); }

		/// <summary>The engine's own flatten time for today (firms with their own close time can differ).</summary>
		public static TimeSpan EngineFlattenToday
		{
			get { return IsEarlyCloseDay(DateTime.Now) && EarlyFlattenTime < FlattenTime ? EarlyFlattenTime : FlattenTime; }
		}

		/// <summary>Settings: the early-close days (dates like 2026-11-27, comma list) and the flatten time for them.
		/// Returns "" when saved, or what is wrong with the text.</summary>
		public static string SetEarlyClose(string days, TimeSpan time)
		{
			var set = new HashSet<string>();
			foreach (string raw in (days ?? "").Split(',', ';', '\n', '\r', ' '))
			{
				string s = raw.Trim();
				if (s.Length == 0) continue;
				DateTime d;
				if (!DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return "'" + s + "' is not a date like 2026-11-27.";
				set.Add(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
			}
			lock (sync)
			{
				earlyCloseDays = set;
				EarlyFlattenTime = time;
				Log("early close: " + (set.Count == 0 ? "no days" : string.Join(", ", set.OrderBy(x => x, StringComparer.Ordinal))) + "; flatten " + time.ToString(@"hh\:mm") + " unless the firm has its own early time");
				SaveSettings();
			}
			return "";
		}

		public static string SizeLabel(AccountSize s)
		{
			switch (s)
			{
				case AccountSize.K25: return "25K";
				case AccountSize.K50: return "50K";
				case AccountSize.K75: return "75K";
				case AccountSize.K100: return "100K";
				case AccountSize.K150: return "150K";
				default: return "?";
			}
		}

		public static AccountSize SizeFromLabel(string label)
		{
			switch ((label ?? "").Trim().ToUpperInvariant())
			{
				case "25K": return AccountSize.K25;
				case "50K": return AccountSize.K50;
				case "75K": return AccountSize.K75;
				case "100K": return AccountSize.K100;
				case "150K": return AccountSize.K150;
				default: return AccountSize.Unknown;
			}
		}

		public static readonly string[] SizeLabels = { "?", "25K", "50K", "75K", "100K", "150K" };

		/// <summary>v0.2.11: the Payout goal cell. "Max" = the biggest payout the account's rules allow; a number = dollars the
		/// trader wants to take home (after the split). Empty clears it. Returns "" when accepted, otherwise why it was refused
		/// (more than one payout may pay, less than the minimum, an account without payouts).</summary>
		public static string SetPayoutGoal(string account, string text)
		{
			lock (sync)
			{
				AccountInfo ai;
				if (!infos.TryGetValue(account, out ai)) return "";
				string t = (text ?? "").Trim().Replace(",", "").Replace("$", "");
				if (t.Length == 0)
				{
					ai.PayoutGoal = double.NaN; ai.PayoutGoalMax = false;
					Log(account + " payout goal cleared");
					SaveSettings();
					return "";
				}
				RuleProfile r = ai.Rules;
				if (r == null || r.PayoutSplit <= 0)
					return "This account has no payouts under its rules (an evaluation, or the rules are not set yet). Pick the funded rule row in the Rules column first.";
				double maxTake = r.PayoutCap > 0 ? TakeHomeOf(r, r.PayoutCap) : double.NaN;
				double minTake = r.PayoutMin > 0 ? TakeHomeOf(r, r.PayoutMin) : 0;
				if (t.Equals("max", StringComparison.OrdinalIgnoreCase))
				{
					if (r.PayoutCap <= 0) return "This account type has no payout cap, so there is no Max. Type the dollars you want to take home.";
					ai.PayoutGoalMax = true; ai.PayoutGoal = double.NaN;
					Log(account + " payout goal: Max (request " + r.PayoutCap.ToString("N2") + ", take home " + maxTake.ToString("N2") + ")");
					SaveSettings();
					return "";
				}
				double g;
				if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out g) || g <= 0)
					return "Type Max, or the dollars you want to take home from the payout.";
				if (!double.IsNaN(maxTake) && g > maxTake + 0.005)
					return "The most one payout can pay you on " + RuleLabel(ai) + " is $" + maxTake.ToString("N2") + ": a $" + r.PayoutCap.ToString("N0") + " request less the firm's " + ((1 - r.PayoutSplit) * 100).ToString("0.##", CultureInfo.InvariantCulture) + "%. Type Max for that.";
				if (g < minTake - 0.005)
					return "The smallest payout is a $" + r.PayoutMin.ToString("N0") + " request, which pays you $" + minTake.ToString("N2") + ".";
				ai.PayoutGoal = g; ai.PayoutGoalMax = false;
				Log(account + " payout goal: take home " + g.ToString("N2") + " (request " + RequestFor(r, g).ToString("N2") + ")");
				SaveSettings();
				return "";
			}
		}

		// ---- v0.2.11 payout arithmetic (gross request <-> take-home <-> balance needed) ----

		/// <summary>What a request pays the trader: the split, less Take Profit's $50 fee on payouts up to $250.</summary>
		private static double TakeHomeOf(RuleProfile r, double request)
		{
			double net = request * r.PayoutSplit;
			if (r.Kind != ProfileKind.Custom && net > 0 && net <= 250) net = Math.Max(0, net - 50);
			return net;
		}

		/// <summary>The request that pays the trader 'takeHome' (inverse of TakeHomeOf), within the minimum and the cap.</summary>
		private static double RequestFor(RuleProfile r, double takeHome)
		{
			double req = takeHome / r.PayoutSplit;
			if (r.Kind != ProfileKind.Custom && req * r.PayoutSplit <= 250) req = (takeHome + 50) / r.PayoutSplit;
			if (r.PayoutMin > 0) req = Math.Max(req, r.PayoutMin);
			if (r.PayoutCap > 0) req = Math.Min(req, r.PayoutCap);
			return req;
		}

		/// <summary>The biggest request the rules allow at this balance: a share of total profit (Flex), a multiple of the profit
		/// since the last payout (Daily), never below the buffer; all profit when none of those apply; then the cap.</summary>
		private static double MaxRequestAt(RuleProfile r, double balance, double start, double cycleStart)
		{
			double m = double.PositiveInfinity;
			bool any = false;
			if (r.PayoutPct > 0) { m = Math.Min(m, r.PayoutPct * (balance - start)); any = true; }
			if (r.PayoutCycleMult > 0) { m = Math.Min(m, r.PayoutCycleMult * (balance - cycleStart)); any = true; }
			if (r.PayoutBuffer > 0) { m = Math.Min(m, balance - r.PayoutBuffer); any = true; }
			if (!any) m = balance - start;
			if (r.PayoutCap > 0) m = Math.Min(m, r.PayoutCap);
			return Math.Max(0, m);
		}

		/// <summary>The balance at which 'request' is allowed (inverse of MaxRequestAt); after the first payout also above the
		/// cycle's start when each cycle must be in profit.</summary>
		private static double BalanceFor(RuleProfile r, double request, double start, double cycleStart, int payoutsPaid)
		{
			double b = double.NegativeInfinity;
			bool any = false;
			if (r.PayoutPct > 0) { b = Math.Max(b, start + request / r.PayoutPct); any = true; }
			if (r.PayoutCycleMult > 0) { b = Math.Max(b, cycleStart + request / r.PayoutCycleMult); any = true; }
			if (r.PayoutBuffer > 0) { b = Math.Max(b, r.PayoutBuffer + request); any = true; }
			if (!any) b = start + request;
			if (r.PayoutCyclePositive && payoutsPaid > 0) b = Math.Max(b, cycleStart + 0.01);
			return b;
		}

		/// <summary>A payout left the balance: a new cycle starts from the cash now (counts reset, payout locks cleared; the
		/// payout day itself belongs to the old cycle). On rows that lock the drawdown on a request, that lock now holds.</summary>
		private static void NewPayoutCycle(AccountInfo ai, RuleProfile r, double paid)
		{
			bool wasLocked = ai.PayoutLocked;
			ai.PayoutsPaid++;
			TrailFloorPaid(ai, paid);		// v0.5.0: the rising floor's high comes down with the payout
			// v0.4.0: a payout is not a loss: the day start drops with it, or the daily loss limit would read it as one
			// (a $2,500 payout = "down 2,500 today" = done for the day, and every account with it)
			if (!double.IsNaN(ai.DayStart)) ai.DayStart -= paid;
			ai.CycleStart = ai.Cash;
			ai.CycleWinDays = 0;
			ai.CycleSkipDay = ai.DayKey;
			ai.PayoutLocked = false; ai.PayoutLockCash = double.NaN; ai.PayoutDayStop = "";
			if (ai.LockReason.StartsWith("payout")) ai.LockReason = "";
			if (r.DrawdownLocksOnPayout) ai.PayoutRequested = true;
			ClearCard("lock-" + ai.Name + "-Payout ready");
			Log(ai.Name + " PAYOUT PAID: " + paid.ToString("N2") + " left the balance (payout #" + ai.PayoutsPaid + "); new cycle from " + ai.Cash.ToString("N2") + (wasLocked ? "; unlocked" : ""));
			RaiseCard(CardSeverity.Info, ai.Name, "Payout paid " + ShortName(ai.Name), "$" + paid.ToString("N2") + " left the balance. A new payout cycle starts from $" + ai.Cash.ToString("N2") + (wasLocked ? "; the account is unlocked" : "") + ".", false, "payout-paid-" + ai.Name);
			// v0.4.1: a heads-up a whole cycle early when the NEXT payout can move the trader to Elite Live (time to pay out the others)
			string lw = LiveMoveWarning(ai);
			if (lw.Length > 0) { Log(ai.Name + " LIVE MOVE heads-up: " + lw); RaiseCard(CardSeverity.Warning, ai.Name, "Next payout: Live move " + ShortName(ai.Name), lw, true, "livemove-next-" + ai.Name); }
			SaveState();
		}

		// ---- v0.4.1: Tradeify's move to Elite Live (help center article 12969284, read 2026-11-18) ----
		// After 3 payouts on one account, or 10 in all since the last move, Tradeify may move the trader to Elite Live. It is
		// mandatory: every sim funded and eval account closes, whatever is left in them is lost, and only accounts that have had
		// a payout get a live account (starting at $0, 80/20). So before the payout that can trigger it the trader wants every
		// other funded account paid at least once, little left anywhere, and no eval in progress.
		public static int LiveMovePerAccount = 3, LiveMoveTotal = 10;

		/// <summary>Payouts the engine has seen for this firm's accounts: the roster, plus accounts it knows from earlier (state
		/// rows: blown or closed accounts count too, so the total can only run high, never low).</summary>
		private static int FirmPayouts(FirmDef def)
		{
			int n = 0;
			var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (AccountInfo a in infos.Values)
				if (a.FirmDef != null && a.FirmDef.Id == def.Id) { n += a.PayoutsPaid; seen.Add(a.Name); }
			foreach (var kv in stateRaw)
			{
				if (!kv.Key.EndsWith(".payoutsPaid", StringComparison.OrdinalIgnoreCase)) continue;
				string name = kv.Key.Substring(0, kv.Key.Length - ".payoutsPaid".Length);
				if (seen.Contains(name)) continue;
				FirmDef f = CustomFirmFor(name);
				int p;
				if (f != null && f.Id == def.Id && int.TryParse(kv.Value, out p)) n += p;
			}
			return n;
		}

		/// <summary>"" or the warning for this account's NEXT payout: it is the 3rd on this account or the 10th in all (Tradeify).</summary>
		private static string LiveMoveWarning(AccountInfo ai)
		{
			if (ai.FirmDef == null || ai.FirmDef.Name.IndexOf("Tradeify", StringComparison.OrdinalIgnoreCase) < 0) return "";
			int total = FirmPayouts(ai.FirmDef);
			bool third = ai.PayoutsPaid + 1 >= LiveMovePerAccount, tenth = total + 1 >= LiveMoveTotal;
			if (!third && !tenth) return "";
			var unpaid = infos.Values.Where(a => !ReferenceEquals(a, ai) && a.Connected && a.FirmDef != null && a.FirmDef.Id == ai.FirmDef.Id
				&& a.Rules != null && a.Rules.PayoutSplit > 0 && a.PayoutsPaid == 0).Select(a => a.Name).ToList();
			var evals = infos.Values.Where(a => a.Connected && a.FirmDef != null && a.FirmDef.Id == ai.FirmDef.Id && a.Rules != null
				&& a.Rules.ProfitTarget > 0 && !a.LockedPassed).Select(a => a.Name).ToList();
			return "The next payout on " + ShortName(ai.Name) + " is " + (third ? "its #" + (ai.PayoutsPaid + 1) : "") + (third && tenth ? " and " : "")
				+ (tenth ? "your #" + (total + 1) + " in all (the engine has seen " + total + "; check Tradeify's count)" : "")
				+ ". Tradeify may then move you to Elite Live, and you can't say no: every sim funded and eval account closes, what is left in them is lost, and an account with no payout gets nothing. Live accounts start at $0 and pay 80%."
				+ (unpaid.Count > 0 ? " Not paid yet (they'd get nothing): " + string.Join(", ", unpaid.Select(x => ShortName(x))) + "." : " Every other funded account has had a payout.")
				+ (evals.Count > 0 ? " Evals in progress (they'd close): " + string.Join(", ", evals.Select(x => ShortName(x))) + "." : "")
				+ " Before you request it: pay out the others first, keep little in any account, and have no eval running.";
		}

		/// <summary>The Payout column in plain words.</summary>
		private static string PayoutText(AccountInfo ai, RuleProfile r)
		{
			bool goal = ai.PayoutGoalMax || !double.IsNaN(ai.PayoutGoal);
			if (!goal) return "";
			if (ai.PayoutGoalMax && r.PayoutCap <= 0) return "no cap on this account: type an amount";
			if (double.IsNaN(ai.PayoutBalance)) return "";
			string days = r.PayoutWinDays > 0 ? ai.CycleWinDays + " of " + r.PayoutWinDays + " winning days" + (ai.PayoutTodayWins ? " + today" : "") : "";
			// v0.4.1: the next payout can move the trader to Elite Live (#3 on this account or #10 in all): said in every state
			string live = "";
			if (ai.FirmDef != null && ai.FirmDef.Name.IndexOf("Tradeify", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				bool third = ai.PayoutsPaid + 1 >= LiveMovePerAccount;
				int total = third ? 0 : FirmPayouts(ai.FirmDef);
				if (third || total + 1 >= LiveMoveTotal)
					live = " · " + (third ? "payout #" + (ai.PayoutsPaid + 1) + " here" : "payout #" + (total + 1) + " in all") + ": may move you to Live (see the card)";
			}
			if (ai.PayoutLocked)
				return "Ready: request $" + ai.PayoutRequest.ToString("N0") + " (you get $" + ai.PayoutTakeHome.ToString("N0") + "). Locked until it is paid" + live;
			if (ai.PayoutDayStop.Length > 0 && ai.PayoutDayStop == ai.DayKey)
				return "Winning day banked (" + (ai.CycleWinDays + 1) + " of " + r.PayoutWinDays + "). Done for today" + live;
			return "$" + ai.PayoutTakeHome.ToString("N0") + " to you at $" + ai.PayoutBalance.ToString("N0") + (days.Length > 0 ? " · " + days : "") + live;
		}

		// Best day the firm has on record for the account, entered by hand when the engine was not
		// watching (it only learns days it sees itself). NaN clears it.
		public static void SetBestDay(string account, double bestDay)
		{
			lock (sync)
			{
				AccountInfo ai;
				if (!infos.TryGetValue(account, out ai)) return;
				ai.BestDay = bestDay;
				Log(ai.Name + " best day set by hand: " + (double.IsNaN(bestDay) ? "cleared" : bestDay.ToString("N2")));
				SaveState();
			}
		}

		/// <summary>v0.2.6, right-click "Payout requested": on a rule row that locks on payout (Tradeify funded) the minimum
		/// balance is fixed at start + lock-above from now on, as the firm does the moment a payout is requested. The engine
		/// cannot see the request itself, so the trader marks it.</summary>
		public static void SetPayoutRequested(string account, bool on)
		{
			lock (sync)
			{
				AccountInfo ai;
				if (!infos.TryGetValue(account, out ai)) return;
				ai.PayoutRequested = on;
				string level = ai.Rules != null ? (ai.Rules.StartBalance + ai.Rules.DrawdownLockAbove).ToString("N0") : "?";
				Log(account + (on ? " payout requested (marked by the trader): drawdown locked at " + level : " payout-requested mark removed: the drawdown trails again"));
				RaiseCard(CardSeverity.Info, account, (on ? "Drawdown locked " : "Payout mark removed ") + ShortName(account),
					on ? "Payout requested: the liquidation level is fixed at " + level + " from now on." : "The drawdown trails from the end-of-day high again.", false, "payout-req-" + account);
				SaveState();
			}
		}

		/// <summary>For the row menu: 0 = the account's rules do not lock on a payout request, 1 = they do (not marked yet), 2 = marked.</summary>
		public static int PayoutRequestState(string account)
		{
			lock (sync)
			{
				AccountInfo ai;
				if (!infos.TryGetValue(account, out ai)) return 0;
				if (ai.PayoutRequested) return 2;
				return ai.Rules != null && ai.Rules.DrawdownLocksOnPayout ? 1 : 0;
			}
		}

		/// <summary>Kept for old callers: excluding is gone, so "exclude" switches the account to watch instead.</summary>
		public static void SetExcluded(string account, bool excluded)
		{
			if (excluded) SetWatch(account, true);
		}

		public static void SetWatch(string account, bool watch)
		{
			lock (sync)
			{
				AccountInfo ai;
				if (!infos.TryGetValue(account, out ai)) return;
				ai.Watch = watch;
				Log(account + (watch ? " watch: rules only, never copied or fixed" : " following again"));
				SaveSettings();
			}
		}

		public static void ClearLock(string account)
		{
			lock (sync)
			{
				AccountInfo ai;
				if (!infos.TryGetValue(account, out ai)) return;
				ai.LockedDrawdown = false; ai.LockedCapDay = ""; ai.LockReason = "";
				// v0.2.11: clearing a payout lock = not taking that payout now. The goal is cleared too, or the account would
				// lock again on the next pass (set a new goal when wanted). A day stop is cleared for the rest of today only.
				if (ai.PayoutLocked)
				{
					ai.PayoutLocked = false; ai.PayoutLockCash = double.NaN; ai.PayoutGoal = double.NaN; ai.PayoutGoalMax = false;
					ClearCard("lock-" + ai.Name + "-Payout ready");
					Log(account + " payout lock cleared by trader: payout goal cleared, the cycle continues");
					RaiseCard(CardSeverity.Info, account, "Payout lock cleared " + ShortName(account), "Unlocked without a payout. The payout goal was cleared so it does not lock again; type a new one when you want it. Winning days so far are kept.", false, "payout-unlock-" + account);
					SaveSettings();
				}
				if (ai.PayoutDayStop.Length > 0 && ai.PayoutDayStop == ai.DayKey)
				{
					ai.PayoutDayStop = "override:" + ai.DayKey;
					Log(account + " payout day stop cleared by trader for today");
				}
				// v0.3.0: done for the day after a stop-out is the trader's own rule; it ends at the day roll, not by hand
				// (v0.4.0: so do the daily loss limit, the floor and "one done = all done")
				if (ai.StopDay.Length > 0 && ai.StopDay == ai.DayKey)
				{
					string why = ai.StopDayWhy.Length > 0 ? ai.StopDayWhy : StopDayReason;
					if (!ai.LockedPassed) ai.LockReason = why;
					Log(account + " clear lock: still done for today (" + why + "; it ends at the day roll)");
					RaiseCard(CardSeverity.Info, account, "Still done for today " + ShortName(account), "This lock is your rule (" + why + "). It can't be cleared; it ends by itself when the day rolls at " + DayRollHour + ":00.", false, "stopday-clear-" + account);
				}
				Log(account + " lock cleared by trader (passed-lock and stop-out lock cannot be cleared)");
				SaveState();
			}
		}

		// ================================================================ blown accounts
		// A blown account stays on the broker login for a while (liquidation-only), and a recurring subscription
		// brings it back under the same name with a fresh start balance. The flag keeps it off the roster and
		// untouched until that fresh start shows up, then clears itself and the saved state so it starts clean.
		private static readonly Dictionary<string, double> blown = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);	// name -> cash when flagged (NaN = unknown)

		public static string BlownList { get { lock (sync) return string.Join(", ", blown.Keys.OrderBy(k => k)); } }

		public static void SetBlown(string account, bool on)
		{
			lock (sync)
			{
				if (on) MarkBlown(account);
				else if (blown.ContainsKey(account)) ClearBlown(account, "unflagged by the trader");
			}
		}

		/// <summary>The Settings box: the full list of blown account names. Names dropped from it are unflagged.</summary>
		public static void SetBlownList(string names)
		{
			lock (sync)
			{
				var wanted = new HashSet<string>((names ?? "").Split(',', ';', '\n').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);
				foreach (string n in blown.Keys.Where(k => !wanted.Contains(k)).ToList()) ClearBlown(n, "removed from the blown list");
				foreach (string n in wanted.Where(k => !blown.ContainsKey(k)).ToList())
				{
					// v0.4.0 rule 9: flagging blown takes an account out of the engine (no hard stop, no lock): not by hand while one is done for the day
					AccountInfo done;
					if (AnyDoneToday() && infos.TryGetValue(n, out done) && done.Connected) { Log(n + " NOT flagged blown: an account is done for the day (the engine flags a really blown account by itself)"); continue; }
					MarkBlown(n);
				}
			}
		}

		private static void MarkBlown(string account)
		{
			AccountInfo ai;
			double cash = double.NaN;
			if (infos.TryGetValue(account, out ai))
			{
				cash = ai.Connected ? ai.Cash : double.NaN;
				infos.Remove(account);
				UnhookAccount(ai.Account);
			}
			blown[account] = cash;
			Log(account + " BLOWN: off the roster, never touched again; back when it connects with a fresh start balance" + (double.IsNaN(cash) ? "" : " (cash now " + cash.ToString("N2") + ")"));
			SaveSettings();
		}

		private static void ClearBlown(string account, string why)
		{
			blown.Remove(account);
			foreach (string k in stateRaw.Keys.Where(k => k.StartsWith(account + ".", StringComparison.OrdinalIgnoreCase)).ToList()) stateRaw.Remove(k);	// no old highs, best days or locks
			Log(account + " blown flag cleared (" + why + "); its saved state was wiped so it starts fresh");
			SaveSettings(); SaveState();
		}

		/// <summary>A blown account is connected again: is it the fresh one? Yes when its cash sits on a start balance its
		/// firm uses (1% tolerance) and is not the cash it was flagged with. Firm unknown: cash at least 1,000 over the flagged cash.</summary>
		private static bool FreshStart(Account a, double flaggedCash)
		{
			double cash = a.Get(AccountItem.CashValue, Currency.UsDollar);
			if (!double.IsNaN(flaggedCash) && Math.Abs(cash - flaggedCash) < 1) return false;
			var starts = new List<double>();
			FirmDef def = CustomFirmFor(a.Name);
			if (def != null) starts.AddRange(def.Rules.Select(r => r.StartBalance));
			else if (FirmFor(a.Name) == Firm.TakeProfitTrader) starts.AddRange(RuleProfile.Sizes);
			starts.RemoveAll(x => x <= 0);
			if (starts.Count > 0) return starts.Any(x => Math.Abs(cash - x) <= x * 0.01);
			return !double.IsNaN(flaggedCash) && cash >= flaggedCash + 1000;
		}

		// ================================================================ roster
		private static bool IsSim(Account a)
		{
			if (a == null) return true;
			string n = a.Name ?? "";
			if (n.StartsWith("Sim", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Playback", StringComparison.OrdinalIgnoreCase)
				|| n.Equals("Backtest", StringComparison.OrdinalIgnoreCase)) return true;
			string cn = a.Connection != null && a.Connection.Options != null ? (a.Connection.Options.Name ?? "") : "";
			return cn.IndexOf("Simulat", StringComparison.OrdinalIgnoreCase) >= 0 || cn.IndexOf("Playback", StringComparison.OrdinalIgnoreCase) >= 0;
		}

		/// <summary>An account off its connection this long leaves the roster. Long enough to ride out a reconnect
		/// storm (2026-11-02: three minutes of socket kicks), short enough that a blown account is gone soon.</summary>
		public static double RosterGraceSeconds = 300;

		private static bool IsConnected(Account a)
		{
			return a != null && a.Connection != null && a.Connection.Status == ConnectionStatus.Connected;
		}

		private static bool PassesFilter(string name)
		{
			if (string.IsNullOrWhiteSpace(AccountFilter)) return true;
			return AccountFilter.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0)
				.Any(f => name.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0);
		}

		/// <summary>Which firm an account belongs to, from the account name. Rules only apply to a known firm.</summary>
		public static Firm FirmFor(string name)
		{
			string n = (name ?? "").ToUpperInvariant();
			if (n.StartsWith("TAKEPROFIT")) return Firm.TakeProfitTrader;
			return Firm.Unknown;
		}

		private static ProfileKind GuessProfile(string name)
		{
			// Take Profit Trader: "TAKEPROFIT" + digits is a Test account (the trader's rule). A passed
			// account stops connecting and a new one appears; if its name says PRO it is guessed PRO.
			// Either way a card asks the trader to confirm once, and the answer is remembered.
			string n = (name ?? "").ToUpperInvariant();
			if (FirmFor(name) == Firm.TakeProfitTrader)
			{
				string rest = n.Substring("TAKEPROFIT".Length);
				if (rest.Length > 0 && rest.All(char.IsDigit)) return ProfileKind.Test;
				if (rest.Contains("PROPLUS") || rest.Contains("PRO+")) return ProfileKind.PROPlus;
				if (rest.Contains("PRO")) return ProfileKind.PRO;
				if (rest.Contains("TEST") || rest.Contains("EVAL")) return ProfileKind.Test;
				return ProfileKind.Test;
			}
			if (n.Contains("PROPLUS") || n.Contains("PRO+")) return ProfileKind.PROPlus;
			if (n.Contains("TEST") || n.Contains("EVAL")) return ProfileKind.Test;
			if (n.Contains("PRO")) return ProfileKind.PRO;
			return ProfileKind.Unknown;
		}

		private static string ProfileWord(ProfileKind k)
		{
			switch (k)
			{
				case ProfileKind.Test: return "Test";
				case ProfileKind.PRO: return "PRO";
				case ProfileKind.PROPlus: return "PRO+";
				case ProfileKind.PROPlusDev: return "PRO+ Development";
				default: return k.ToString();
			}
		}

		private static bool IsDigitOnlyTpt(string name)
		{
			if (FirmFor(name) != Firm.TakeProfitTrader) return false;
			string rest = name.Substring("TAKEPROFIT".Length);
			return rest.Length > 0 && rest.All(char.IsDigit);
		}

		private static void AskProfile(AccountInfo ai)
		{
			if (ai.ProfileConfirmed || ai.Firm != Firm.TakeProfitTrader) return;
			// The trader's rule: TAKEPROFIT + digits is a Test account. No question asked.
			if (IsDigitOnlyTpt(ai.Name))
			{
				ai.Profile = ProfileKind.Test;
				ai.ProfileConfirmed = true;
				ai.Rules = RulesFor(ai);
				SaveSettings();
				return;
			}
			// Anything else (a passed account comes back under a new name) is asked about once.
			RaiseCard(CardSeverity.Warning, ai.Name, "New account " + ShortName(ai.Name) + ": Test or PRO?",
				ai.Name + " just connected. Treating it as " + ProfileWord(ai.Profile) + " for now, from the name. Pick the right one and it's remembered.",
				true, "profile-" + ai.Name, new[] { "Test", "PRO", "PRO+" });
		}

		/// <summary>The part of the name the trader recognizes: the digits after TAKEPROFIT, or the full name.</summary>
		public static string ShortName(string name)
		{
			if (FirmFor(name) == Firm.TakeProfitTrader && name.Length > "TAKEPROFIT".Length)
				return name.Substring("TAKEPROFIT".Length);
			return name;
		}

		/// <summary>A button on a card was pressed. Handled by the card's key.</summary>
		public static void CardAction(int cardId, string action)
		{
			// v0.4.1: a click on a card button (a chart or the window): busy = nothing happens this time (click it again)
			if (!Monitor.TryEnter(sync, 1000)) { Log("card " + cardId + " button '" + action + "' skipped: the engine was busy; click it again"); return; }
			try
			{
				Card c = cards.FirstOrDefault(x => x.Id == cardId);
				if (c == null || c.Key == null) return;
				if (FirmCardAction(c, action)) return;
				if (c.Key.StartsWith("profile-"))
				{
					string account = c.Key.Substring("profile-".Length);
					AccountInfo ai;
					if (!infos.TryGetValue(account, out ai)) return;
					ProfileKind k = action == "PRO" ? ProfileKind.PRO : action == "PRO+" ? ProfileKind.PROPlus : ProfileKind.Test;
					ai.Profile = k;
					ai.ProfileConfirmed = true;
					ai.Rules = RulesFor(ai);
					ai.EodHigh = double.NaN; ai.Peak = double.NaN; ai.MinBalance = double.NaN;
					Log(account + " confirmed as " + ProfileWord(k) + " by the trader");
					SaveSettings();
				}
				c.Acked = true;
			}
			finally { Monitor.Exit(sync); }
		}

		/// <summary>The rule set for an account: the firm's table, or nothing for an unknown firm.</summary>
		private static RuleProfile RulesFor(AccountInfo ai)
		{
			if (ai.Firm == Firm.TakeProfitTrader) return RuleProfile.For(ai.Profile, ai.Size);
			if (ai.Firm == Firm.Custom && ai.FirmDef != null && ai.RuleKey.Length > 0)
			{
				FirmRule r = ai.FirmDef.Rules.FirstOrDefault(x => x.Key == ai.RuleKey);
				return r != null ? r.ToProfile() : null;
			}
			return null;
		}

		private static AccountSize GuessSize(string name)
		{
			string n = name.ToUpperInvariant();
			if (n.Contains("150K") || n.Contains("150000")) return AccountSize.K150;
			if (n.Contains("100K") || n.Contains("100000")) return AccountSize.K100;
			if (n.Contains("75K") || n.Contains("75000")) return AccountSize.K75;
			if (n.Contains("50K") || n.Contains("50000")) return AccountSize.K50;
			if (n.Contains("25K") || n.Contains("25000")) return AccountSize.K25;
			return AccountSize.Unknown;
		}

		private static void RefreshRoster()
		{
			List<Account> live;
			lock (Account.All)
				live = Account.All.Where(a => (TestMode ? IsTestAccount(a) : !IsSim(a)) && PassesFilter(a.Name ?? "")).ToList();

			foreach (Account a in live)
			{
				AccountInfo ai;
				if (!infos.TryGetValue(a.Name, out ai))
				{
					// NinjaTrader remembers every account it ever saw on any connection (old evals, other
					// firms, blown accounts). Only accounts whose connection is up right now join the roster;
					// their settings and state wait on disk until then. A flagged-blown account joins only
					// once it is back with a fresh start balance.
					if (!IsConnected(a))
						continue;
					double flaggedCash;
					if (blown.TryGetValue(a.Name, out flaggedCash))
					{
						if (!FreshStart(a, flaggedCash)) continue;
						ClearBlown(a.Name, "fresh start balance " + a.Get(AccountItem.CashValue, Currency.UsDollar).ToString("N0"));
						RaiseCard(CardSeverity.Info, a.Name, "Fresh start: " + a.Name, "This account was flagged blown and is back on a start balance. It joins the roster clean.", false, "fresh-" + a.Name);
					}
					ai = new AccountInfo { Name = a.Name, Account = a };
					HookAccount(a);
					ai.Firm = FirmFor(a.Name);
					ai.Profile = GuessProfile(a.Name);
					ai.Size = GuessSize(a.Name);
					infos[a.Name] = ai;
					LoadAccountSettings(ai);
					LoadAccountState(ai);
					ResolveFirm(ai);		// TPT built in, a firm the trader set up, a brokerage account, or unknown (Sim accounts play TPT Test in test mode)
					Log("account seen: " + a.Name + " firm " + FirmName(ai) + " rules " + RuleLabel(ai) + (ai.ProfileConfirmed ? " (confirmed)" : " (guessed)"));
					if (IsConnected(a)) { AskProfile(ai); AskFirm(ai); GuessRuleRow(ai); }
				}
				// Size from the cash value when the name does not say (25,620 cash = a 25K account).
				if (ai.Firm == Firm.TakeProfitTrader && ai.Size == AccountSize.Unknown && IsConnected(a) && ai.Profile != ProfileKind.PROPlus && ai.Profile != ProfileKind.PROPlusDev)
				{
					double cash = a.Get(AccountItem.CashValue, Currency.UsDollar);
					AccountSize guess = AccountSize.Unknown;
					for (int i = 1; i < RuleProfile.Sizes.Length; i++)
						if (cash >= RuleProfile.Sizes[i] - 0.5 * RuleProfile.Sizes[i] * 0.2) guess = (AccountSize)i;	// within 10% below the size
					if (guess != AccountSize.Unknown)
					{
						ai.Size = guess;
						ai.Rules = RulesFor(ai);
						Log(a.Name + " size guessed " + guess + " from cash " + cash.ToString("N0") + " (change it in the window if wrong)");
						SaveSettings();
					}
				}
				ai.Account = a;
				bool wasConnected = ai.Connected;
				ai.Connected = IsConnected(a);
				if (wasConnected && !ai.Connected) { ai.DisconnectedAt = DateTime.Now; Log(a.Name + " connection lost"); }
				if (!wasConnected && ai.Connected) { ai.ConnectedSince = DateTime.Now; ai.DisconnectedAt = DateTime.MinValue; Log(a.Name + " connected"); GuessRuleRow(ai); }
				ai.IsLeader = string.Equals(a.Name, leaderName, StringComparison.OrdinalIgnoreCase);
			}
			// accounts that vanished from NinjaTrader entirely (blown accounts drop off the connection)
			foreach (string gone in infos.Keys.Where(k => !live.Any(a => string.Equals(a.Name, k, StringComparison.OrdinalIgnoreCase))).ToList())
			{
				AccountInfo ai = infos[gone];
				if (ai.Connected)
				{
					ai.Connected = false; ai.DisconnectedAt = DateTime.Now;
					Log(gone + " no longer reported by any connection");
					RaiseCard(CardSeverity.Critical, gone, "Account gone", "The connection no longer reports this account (blown, closed, or renamed).", true, "gone-" + gone);
				}
			}
			// A blown account is gone: the firm drops it from the login, or the trader stops connecting to that
			// firm at all. Once an account has been off its connection for RosterGraceSeconds it leaves the roster
			// and the window. A reconnect brings it straight back (settings and state are still on disk).
			foreach (AccountInfo ai in infos.Values.Where(x => !x.Connected && x.DisconnectedAt != DateTime.MinValue && (DateTime.Now - x.DisconnectedAt).TotalSeconds >= RosterGraceSeconds).ToList())
			{
				infos.Remove(ai.Name);
				UnhookAccount(ai.Account);
				Log(ai.Name + " left the roster: off its connection for " + Math.Round(RosterGraceSeconds / 60) + " min (blown, or the firm is not connected); it is back the moment it connects");
			}
			// No leader is ever picked by the engine: a prop-firm eval as the leader would make the live account
			// copy it. With nothing set, copying stays paused and a sticky card asks (once per engine start).
			if (leaderName.Length == 0 && !noLeaderAsked && infos.Values.Any(x => x.Connected && !x.Excluded && !x.Watch))
			{
				noLeaderAsked = true;
				RaiseCard(CardSeverity.Warning, "", "No leader set", "Pick the leader in the window (the dropdown at the top). Nothing is copied until then.", true, "no-leader");
			}
		}

		// ================================================================ tick
		public static bool IsSuperseded { get { return superseded; } }

		/// <summary>This build's engine is running and has finished its first pass, so its micros-only list can be
		/// trusted. False before it starts, during its first second, and once a newer build has taken over.</summary>
		public static bool IsRunning { get { return started && !superseded && firstPassDone; } }
		private static string startedBy = "";

		private static void Tick()
		{
			if (superseded) return;
			object current = AppDomain.CurrentDomain.GetData(TokenSlot);
			if (current != null && !myToken.Equals(current))
			{
				superseded = true;
				Heartbeat(false);
				try { if (timer != null) { timer.Dispose(); timer = null; } } catch { }
				try { UnhookAll(); } catch { }
				Log("engine build " + myToken.Substring(0, 6) + " stopped: a newer build is running. Close and reopen the window.");
				Action hh = Updated;
				if (hh != null) { try { hh(); } catch { } }
				return;
			}
			Heartbeat(true);
			if (!Monitor.TryEnter(sync, 100)) return;
			try
			{
				RefreshRoster();
				DateTime now = DateTime.Now;
				string dayKey = DayKeyFor(now);
				try { ApplyPendingRisk(now); }		// v0.4.0: looser risk settings asked for on an earlier trading day
				catch (Exception ex) { Log("pending settings error: " + ex.Message); }
				foreach (AccountInfo ai in infos.Values.ToList())
				{
					try { Evaluate(ai, now, dayKey); }
					catch (Exception ex) { Log(ai.Name + " evaluate error: " + ex.Message); }
				}
				// v0.3.0 risk rules (CopyRisk.cs): hard stops, size and add-to-loser checks, the stop-out lock
				foreach (AccountInfo ai in infos.Values.ToList())
				{
					try { RiskTick(ai, now); }
					catch (Exception ex) { Log(ai.Name + " risk error: " + ex.Message); }
				}
				try { ReplicationTick(now); }
				catch (Exception ex) { Log("replication error: " + ex.Message); }
				if ((now - lastPersist).TotalSeconds >= 15) { SaveState(); lastPersist = now; }
				var micro = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
				foreach (AccountInfo ai in infos.Values) if (ai.MicroOnly && ai.Connected) micro[ai.Name] = RoomForSize(ai);
				microRooms = micro;
				// v0.4.1: the locked accounts, for a chart button that can't get the engine lock (RiskCheck still refuses entries on them)
				var locked = new Dictionary<string, Account>(StringComparer.OrdinalIgnoreCase);
				foreach (AccountInfo ai in infos.Values) if (ai.IsLocked && ai.Account != null) locked[ai.Name] = ai.Account;
				lockedNow = locked;
				BuildNextAdds();		// v0.4.19: the next add level for the chart (never throws)
				firstPassDone = true;
			}
			finally { Monitor.Exit(sync); }
			FireCardEvents();		// v0.4.1: outside the lock
			Action h = Updated;
			if (h != null) { try { h(); } catch { } }
		}

		public static string DayKeyFor(DateTime t)
		{
			// TPT's day runs 6 PM ET to 5 PM ET: a trade after 16:00 Mountain belongs to the next day.
			DateTime d = t.Hour >= DayRollHour ? t.Date.AddDays(1) : t.Date;
			return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
		}

		private static void Evaluate(AccountInfo ai, DateTime now, string dayKey)
		{
			Account acct = ai.Account;
			if (ai.Excluded) { ai.State = AccountState.Excluded; ai.StateReason = ""; return; }
			if (!ai.Connected) { ai.State = AccountState.Unreachable; ai.StateReason = "connection"; ai.OpenContracts = 0; ai.WorkingOrders = 0; return; }

			// ---- live numbers ----
			ai.Cash = acct.Get(AccountItem.CashValue, Currency.UsDollar);
			ai.Realized = acct.Get(AccountItem.RealizedProfitLoss, Currency.UsDollar);
			double unr = 0, exitCost = 0; int contracts = 0; var posText = new StringBuilder(); bool stale = false;
			List<Position> positions;
			lock (acct.Positions) positions = acct.Positions.Where(p => p.MarketPosition != MarketPosition.Flat).ToList();
			// v0.2.3: the price feed itself. Account.Connection.PriceStatus is the data side of the account's connection.
			bool feedDown = acct.Connection == null || acct.Connection.PriceStatus != ConnectionStatus.Connected;
			foreach (Position p in positions)
			{
				double last = double.NaN;
				NinjaTrader.Data.MarketData md = p.Instrument != null ? p.Instrument.MarketData : null;
				if (md != null && md.Last != null)
				{
					last = md.Last.Price;
					// Any quote counts as life: bid and ask update far more often than trades in a slow market.
					DateTime lt = md.Last.Time;
					if (md.Bid != null && md.Bid.Time > lt) lt = md.Bid.Time;
					if (md.Ask != null && md.Ask.Time > lt) lt = md.Ask.Time;
					if (lt > ai.LastTick) ai.LastTick = lt;
				}
				// v0.2.8: the engine's own feed (micros it trades, with no MES chart or DOM open): newer wins
				DateTime feedTime;
				double feedPrice = FeedLast(p.Instrument, out feedTime);
				if (!double.IsNaN(feedPrice) && (double.IsNaN(last) || last <= 0 || feedTime > ai.LastTick)) last = feedPrice;
				if (feedTime > ai.LastTick) ai.LastTick = feedTime;
				if (IsMicro(p.Instrument) && (ai.MicroOnly || md == null || md.Last == null)) EnsurePrices(p.Instrument);
				if (double.IsNaN(last) || last <= 0) { stale = true; continue; }
				unr += p.GetUnrealizedProfitLoss(PerformanceUnit.Currency, last);
				exitCost += p.Quantity * (PassSlipTicks * p.Instrument.MasterInstrument.TickSize * p.Instrument.MasterInstrument.PointValue
					+ (IsMicro(p.Instrument) ? ExitCommissionMicro : ExitCommissionFull));
				bool micro = p.Instrument.MasterInstrument.Name.StartsWith("M", StringComparison.OrdinalIgnoreCase) && p.Instrument.MasterInstrument.Name.Length == 3;
				contracts += micro ? p.Quantity : p.Quantity * 10;
				if (posText.Length > 0) posText.Append(", ");
				posText.Append(p.MarketPosition == MarketPosition.Long ? "+" : "-").Append(p.Quantity).Append(' ').Append(p.Instrument.MasterInstrument.Name);
			}
			ai.Unrealized = unr;
			ai.ExitCost = exitCost;
			ai.OpenContracts = contracts;
			ai.PositionText = positions.Count == 0 ? "flat" : posText.ToString();
			ai.PriceStale = positions.Count > 0 && (stale || feedDown || (DateTime.Now - ai.LastTick).TotalSeconds > StaleSeconds);
			ai.StaleWhy = !ai.PriceStale ? "" : feedDown ? "the connection's price feed is not connected" : stale ? "no last price for the instrument" : "no quote (trade, bid or ask) for " + StaleSeconds + " s";
			ai.Value = ai.Cash + ai.Unrealized;
			ai.PersonalFloor = double.NaN; ai.RiskFloor = double.NaN; ai.RiskRoom = double.NaN;		// v0.4.0: set again below for accounts with rules
			int working;
			lock (acct.Orders) working = acct.Orders.Count(o => o.OrderState == OrderState.Working || o.OrderState == OrderState.Accepted);
			ai.WorkingOrders = working;

			RuleProfile r = ai.Rules;
			bool known = r != null && (ai.Firm == Firm.Custom ? ai.RuleKey.Length > 0 : ai.Profile != ProfileKind.Unknown && ai.Size != AccountSize.Unknown);

			// ---- day roll ----
			if (ai.DayKey != dayKey)
			{
				bool firstSight = double.IsNaN(ai.DayStart) || ai.DayKey.Length == 0;
				// v0.2.4: the engine is often not running at the 16:00 roll (restart, NinjaTrader closed). The
				// account is flat at the firm's close, so the old day's closing balance is cash less today's
				// realized P&L, whatever time it is now. Before this, a missed roll skipped the close: the
				// end-of-day high stayed at an older value and the drawdown floor sat $377 too low on
				// 2026-11-05, so the $200 buffer never fired before the firm liquidated five accounts.
				bool liveRoll = !firstSight && ai.DayPnlFresh;
				double eod = liveRoll ? ai.Value : ai.Cash - ai.Realized;
				if (!firstSight)
				{
					double oldDayPnl = liveRoll ? ai.DayPnl : eod - ai.DayStart;
					// Off for more than one session (a weekend counts as one): the cash difference spans several
					// days and is not a single day's P&L, so the best day is left alone and said so.
					DateTime oldDate;
					bool oneSession = liveRoll || (DateTime.TryParseExact(ai.DayKey, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out oldDate)
						&& (now.Date.AddDays(now.Hour >= DayRollHour ? 1 : 0) - oldDate).TotalDays <= 3);
					if (oneSession && (double.IsNaN(ai.BestDay) || oldDayPnl > ai.BestDay)) ai.BestDay = oldDayPnl;
					// v0.2.11: a closed winning day counts toward the payout cycle (not the day a payout was paid: that one
					// belongs to the old cycle). Days the engine did not see one by one are not counted, and it says so.
					if (r != null && r.PayoutWinDays > 0 && ai.DayKey != ai.CycleSkipDay)
					{
						if (oneSession && oldDayPnl >= r.PayoutWinDayMin)
						{
							ai.CycleWinDays++;
							Log(ai.Name + " winning day " + ai.DayKey + " (" + oldDayPnl.ToString("N2") + "): " + ai.CycleWinDays + " of " + r.PayoutWinDays + " this payout cycle");
						}
						else if (!oneSession)
							RaiseCard(CardSeverity.Warning, ai.Name, "Winning days may be missing " + ShortName(ai.Name), "The engine was off for more than one session, so days it did not see are not counted toward the payout. It shows " + ai.CycleWinDays + " of " + r.PayoutWinDays + "; check Tradeify's count.", false, "windays-" + ai.Name);
					}
					if (!liveRoll) Log(ai.Name + " day " + ai.DayKey + " closed from cash (engine was off at the roll): close " + eod.ToString("N2") + (oneSession ? ", day P&L " + oldDayPnl.ToString("N2") : ", P&L since then " + oldDayPnl.ToString("N2") + " spans several days (best day not updated; enter it by hand if one was big)"));
				}
				if (double.IsNaN(ai.EodHigh) || eod > ai.EodHigh) ai.EodHigh = eod;
				ai.DayKey = dayKey;
				ai.DayStart = eod;
				ai.DayStartApprox = !liveRoll;
				if (ai.LockedCapDay.Length > 0 && ai.LockedCapDay != dayKey) { ai.LockedCapDay = ""; if (ai.LockReason.StartsWith("cap")) ai.LockReason = ""; }
				if (ai.PayoutDayStop.Length > 0 && ai.PayoutDayStop != dayKey) { ai.PayoutDayStop = ""; if (ai.LockReason == "payout-day") ai.LockReason = ""; }
				if (ai.StopDay.Length > 0 && ai.StopDay != dayKey)
				{
					ai.StopDay = ""; ai.StopDayWhy = "";
					if (ai.LockReason.StartsWith(DonePrefix, StringComparison.Ordinal)) ai.LockReason = "";
					ClearCard("stopday-" + ai.Name);
					// v0.4.3: the all-done cards are per firm ("alldone-<firm>"); every firm here rolls at the same hour
					foreach (Card c in cards.Where(c => c.Key != null && (c.Key == "stopday-" + ai.Name || c.Key.StartsWith("alldone", StringComparison.Ordinal)) && !c.Acked)) c.Acked = true;
				}
				Log(ai.Name + " day " + dayKey + " start " + ai.DayStart.ToString("N2") + (liveRoll ? "" : " (from cash)"));
			}
			// The day start is the previous close (or its cash proxy), so the end-of-day high can never sit below it.
			if (!double.IsNaN(ai.DayStart) && (double.IsNaN(ai.EodHigh) || ai.DayStart > ai.EodHigh)) ai.EodHigh = ai.DayStart;
			// v0.4.0: money in or out with no trade (a withdrawal, a deposit, a fee) is not the day's P&L: the day start moves with
			// it, or the daily loss limit would read a withdrawal as a loss. Judged only once the account has been flat for 5 s
			// (cash and realized of the last trade have both arrived) and realized has not moved. Accounts with payout rules
			// are left to the payout check (NewPayoutCycle moves the day start).
			if (positions.Count == 0)
			{
				if (ai.FlatSince == DateTime.MinValue) ai.FlatSince = now;
				if ((now - ai.FlatSince).TotalSeconds >= 5)
				{
					bool payoutRow = r != null && r.PayoutSplit > 0;
					double moved = ai.Cash - ai.MoveCash;
					if (!payoutRow && ai.MoveDay == dayKey && !double.IsNaN(ai.MoveCash) && !double.IsNaN(ai.DayStart) && Math.Abs(ai.Realized - ai.MoveRealized) < 0.005 && Math.Abs(moved) >= 50)
					{
						ai.DayStart += moved;
						if (moved < 0) TrailFloorPaid(ai, -moved);		// v0.5.0: a withdrawal lowers the rising floor's high too
						Log(ai.Name + " cash " + (moved < 0 ? "went out" : "came in") + " with no trade (" + moved.ToString("N2") + "): day start is now " + ai.DayStart.ToString("N2") + ", so the daily loss limit does not count it");
						SaveState();
					}
					ai.MoveCash = ai.Cash; ai.MoveRealized = ai.Realized; ai.MoveDay = dayKey;
				}
			}
			else { ai.FlatSince = DateTime.MinValue; ai.MoveCash = double.NaN; }
			ai.DayPnl = ai.Value - ai.DayStart;
			ai.DayPnlFresh = true;

			// v0.2.7: a micros-only account holds nothing full size, whoever placed it (no price needed for this)
			if (!RulesOff) EnforceMicro(ai, now, positions);		// v0.5.0: no micros only with the rules off

			// ---- brokerage floor: the trader's own liquidation level, no buffer on top ----
			if (ai.Firm == Firm.Brokerage && ai.FirmDef != null && ai.FirmDef.Floor > 0)
			{
				ai.MinBalance = ai.FirmDef.Floor;
				ai.DrawdownRoom = ai.Value - ai.MinBalance;
				ai.RiskFloor = ai.MinBalance; ai.RiskRoom = ai.DrawdownRoom;
				if (ai.PriceStale) { ApplyCopyState(ai); ai.StateReason = "stale price, floor check paused"; return; }
				if (!ai.LockedDrawdown && ai.DrawdownRoom <= 0)
				{
					ai.LockedDrawdown = true; ai.LockReason = "floor";
					Act(ai, "FLOOR: value " + ai.Value.ToString("N2") + " <= floor " + ai.MinBalance.ToString("N2"), CardSeverity.Critical, "Floor hit", "Account value reached your floor of " + ai.MinBalance.ToString("N0") + ". Closed and locked. Clear the lock in the window once it is funded again." + ShadowNote());
				}
				if (!ai.IsLocked) Warn(ai, ai.DrawdownRoom <= WarnDollars, "near-dd", "Near the floor", ai.DrawdownRoom.ToString("N0") + " dollars above your floor.");
				EnforceLock(ai, now);
				ApplyCopyState(ai);
				if (!ai.IsLocked && ai.State != AccountState.Drifting) ai.StateReason = "brokerage: floor " + ai.MinBalance.ToString("N0") + (ShadowMode ? " · shadow" : "");
				return;
			}

			if (!known)
			{
				ApplyCopyState(ai);
				if (!ai.IsLocked && ai.State != AccountState.Drifting)
					ai.StateReason = (ai.Firm == Firm.Unknown ? "unknown firm: copied, no rules (see the card)"
						: ai.Firm == Firm.Brokerage ? "brokerage: copied, no rules"
						: ai.Firm == Firm.Custom ? (ai.FirmDef != null && ai.FirmDef.Rules.Count == 0 ? "firm has no rule rows yet" : "pick the rules (Rules column)")
						: ai.Profile == ProfileKind.Unknown && ai.Size == AccountSize.Unknown ? "set profile and size"
						: ai.Profile == ProfileKind.Unknown ? "set profile (Test or PRO)" : "set size") + (ShadowMode ? " · shadow" : "");
				return;
			}

			// ---- trailing drawdown (spec 6.2) ----
			double start = r.StartBalance;
			if (r.DrawdownIntraday)
			{
				if (double.IsNaN(ai.Peak) || ai.Value > ai.Peak) ai.Peak = ai.Value;
				double min = ai.Peak - r.MaxDrawdown;
				if (r.DrawdownStopsAtStart && min > start + r.DrawdownLockAbove) min = start + r.DrawdownLockAbove;
				ai.MinBalance = min;
			}
			else
			{
				double basis = double.IsNaN(ai.EodHigh) ? start : Math.Max(ai.EodHigh, start);
				double min = basis - r.MaxDrawdown;
				if (r.DrawdownStopsAtStart && min > start + r.DrawdownLockAbove) min = start + r.DrawdownLockAbove;
				ai.MinBalance = min;
			}
			// v0.2.6: a firm that locks the drawdown on a payout request (Tradeify funded) fixes the minimum at
			// start + lock-above from the request on, even below the balance that would lock it by itself.
			if (r.DrawdownLocksOnPayout && ai.PayoutRequested) ai.MinBalance = start + r.DrawdownLockAbove;
			ai.DrawdownRoom = ai.Value - ai.MinBalance;
			UpdateRiskFloor(ai, start);		// v0.4.0 rule 7: the start-balance floor, and the room the size rules use

			// ---- consistency (Test / evaluations) ----
			// The firm checks the best day against total profit when you reach the target (Take Profit: best day
			// under 50%; Tradeify Select: at most 40%), and if it fails, the goal becomes best day / percent. So
			// the goal the engine works to is the adjusted one, and the daily cap is the biggest day that does
			// not raise that goal any further. TPT's row carries 49% so the cap stays strictly under half.
			if (r.ConsistencyPct > 0 && r.ProfitTarget > 0)
			{
				ai.TotalProfit = ai.Value - start;
				double best = double.IsNaN(ai.BestDay) ? ai.DayPnl : Math.Max(ai.BestDay, ai.DayPnl);
				ai.ConsistencyPctActual = ai.TotalProfit > 0 ? best / ai.TotalProfit : double.NaN;
				bool custom = r.Kind == ProfileKind.Custom;
				ai.AdjustedTarget = Math.Max(r.ProfitTarget, best / (custom ? r.ConsistencyPct : 0.5) + (custom ? 0 : 0.01));
				double knownBest = double.IsNaN(ai.BestDay) ? 0 : ai.BestDay;
				ai.DailyCap = Math.Max(r.ProfitTarget * r.ConsistencyPct, knownBest);
				ai.CapRoom = ai.DailyCap - ai.DayPnl;
				ai.EffectiveTarget = ai.AdjustedTarget;
			}
			else { ai.DailyCap = double.NaN; ai.CapRoom = double.NaN; ai.ConsistencyPctActual = double.NaN; ai.AdjustedTarget = double.NaN; ai.EffectiveTarget = r.ProfitTarget; }

			// ---- profit target (Test) ----
			ai.TargetRoom = ai.EffectiveTarget > 0 ? (start + ai.EffectiveTarget) - ai.Value : double.NaN;

			// ---- payouts (funded) ----
			if (r.PayoutSplit > 0)
			{
				if (double.IsNaN(ai.CycleStart)) ai.CycleStart = start;		// first sight of a funded account: the cycle starts at the start balance
				ai.BufferProgress = r.PayoutBuffer > 0 ? ai.Value - r.PayoutBuffer : ai.Value - start;
				double grossNow = MaxRequestAt(r, ai.Value, start, ai.CycleStart);
				ai.Withdrawable = grossNow > 0 && grossNow >= r.PayoutMin ? TakeHomeOf(r, grossNow) : 0;

				// v0.2.11: a payout leaving the balance. Locked and flat: any cash drop of at least the minimum payout is the
				// payout (the lock keeps the account from trading; the cash is kept on disk, so a payout paid while NinjaTrader
				// was off is seen at the next start). Unlocked and flat: the same drop with no fill in between (realized
				// unchanged, same day) is a payout requested outside the goal.
				double paidMin = r.PayoutMin > 0 ? r.PayoutMin - 1 : 50;
				if (positions.Count == 0)
				{
					if (ai.PayoutLocked)
					{
						if (double.IsNaN(ai.PayoutLockCash)) { ai.PayoutLockCash = ai.Cash; SaveState(); }
						else if (ai.PayoutLockCash - ai.Cash >= paidMin) NewPayoutCycle(ai, r, ai.PayoutLockCash - ai.Cash);
					}
					else if (ai.FlatDayKey == ai.DayKey && !double.IsNaN(ai.FlatCash) && Math.Abs(ai.Realized - ai.FlatRealized) < 0.005 && ai.FlatCash - ai.Cash >= paidMin)
						NewPayoutCycle(ai, r, ai.FlatCash - ai.Cash);
					ai.FlatCash = ai.Cash; ai.FlatRealized = ai.Realized; ai.FlatDayKey = ai.DayKey;
				}
				else ai.FlatCash = double.NaN;

				// v0.4.2: a funded account with no payout goal gets Max the first time the engine sees it with its funded rules
				// (user, 2026-11-25: "Max should be set automatically as a default when funded accounts come online"). Judged
				// once per account: a goal the trader clears or changes later stays that way.
				if (!ai.PayoutDefaulted)
				{
					ai.PayoutDefaulted = true;
					if (!ai.PayoutGoalMax && double.IsNaN(ai.PayoutGoal) && r.PayoutCap > 0)
					{
						ai.PayoutGoalMax = true;
						Log(ai.Name + " payout goal: Max by default (request " + r.PayoutCap.ToString("N2") + ", take home " + TakeHomeOf(r, r.PayoutCap).ToString("N2") + ")");
						RaiseCard(CardSeverity.Info, ai.Name, "Payout goal Max " + ShortName(ai.Name), "New funded account: its payout goal is Max ($" + r.PayoutCap.ToString("N0") + " request, $"
							+ TakeHomeOf(r, r.PayoutCap).ToString("N0") + " to you). Change it in the Payout column if you want a different amount.", false, "payout-default-" + ai.Name);
					}
					SaveSettings();
				}
				// the goal: the request it needs and the balance that request needs under this firm's rules
				double req = ai.PayoutGoalMax ? r.PayoutCap : !double.IsNaN(ai.PayoutGoal) ? RequestFor(r, ai.PayoutGoal) : 0;
				if (req > 0)
				{
					ai.PayoutRequest = req;
					ai.PayoutTakeHome = TakeHomeOf(r, req);
					ai.PayoutBalance = BalanceFor(r, req, start, ai.CycleStart, ai.PayoutsPaid);
					ai.PayoutGoalRoom = ai.PayoutBalance - ai.Value;
				}
				else { ai.PayoutRequest = double.NaN; ai.PayoutTakeHome = double.NaN; ai.PayoutBalance = double.NaN; ai.PayoutGoalRoom = double.NaN; }
				ai.PayoutTodayWins = r.PayoutWinDays > 0 && ai.DayKey != ai.CycleSkipDay && ai.DayPnl - ai.ExitCost >= r.PayoutWinDayMin + PassDollars;
				ai.PayoutStatus = PayoutText(ai, r);
			}
			else
			{
				ai.BufferProgress = double.NaN; ai.Withdrawable = double.NaN; ai.PayoutGoalRoom = double.NaN;
				ai.PayoutRequest = double.NaN; ai.PayoutTakeHome = double.NaN; ai.PayoutBalance = double.NaN; ai.PayoutStatus = ""; ai.PayoutTodayWins = false;
			}

			// ---- rules that lock (shadow: log + card, no orders) ----
			if (ai.PriceStale)
			{
				ai.State = AccountState.Connected; ai.StateReason = "price stale; drawdown rule paused";
				RaiseCard(CardSeverity.Warning, ai.Name, "Price feed stale", "Position open and " + ai.StaleWhy + ". Drawdown rule paused until quotes return.", false, "stale-" + ai.Name);
				return;
			}
			ClearCard("stale-" + ai.Name);

			// A passed lock is only as good as the goal it was measured against. If the goal moves up
			// (a best day entered by hand, or a big day that raised the consistency goal) and the
			// balance is now short of it, the account did not pass after all: unlock and carry on.
			if (ai.LockedPassed && ai.EffectiveTarget > 0 && ai.Value < start + ai.EffectiveTarget)
			{
				ai.LockedPassed = false; if (ai.LockReason == "passed") ai.LockReason = "";
				ClearCard("lock-" + ai.Name + "-Test passed");
				Log(ai.Name + " passed lock released: goal is now " + ai.EffectiveTarget.ToString("N2") + ", value " + ai.Value.ToString("N2"));
				RaiseCard(CardSeverity.Warning, ai.Name, "Not passed after all " + ShortName(ai.Name), "Value " + ai.Value.ToString("N2") + " is short of the goal " + (start + ai.EffectiveTarget).ToString("N2") + " (the exit filled lower than estimated, or the consistency goal moved up). " + ai.TargetRoom.ToString("N2") + " dollars to go. Unlocked.", false, "unpassed-" + ai.Name);
				SaveState();
			}
			// v0.2.10: only when the value after paying for the exit (slippage + commission on every open contract) still
			// clears the goal, so the market exit cannot land under it.
			if (ai.EffectiveTarget > 0 && !ai.LockedPassed && ai.Value - ai.ExitCost >= start + ai.EffectiveTarget + PassDollars)
			{
				ai.LockedPassed = true; ai.LockReason = "passed";
				Act(ai, "PASSED: value " + ai.Value.ToString("N2") + " less exit cost " + ai.ExitCost.ToString("N2") + " >= goal " + (start + ai.EffectiveTarget).ToString("N2"), CardSeverity.Critical, "Test passed", "Value reached the profit target of " + ai.EffectiveTarget.ToString("N0") + ". Locked for good." + ShadowNote());
			}
			// v0.2.11: payout goal. Closed and locked only when EVERY condition holds after paying for the exit (slippage +
			// commission on each open contract, as the pass rule): the balance the request needs, and the winning days of
			// the cycle (today counts once its P&L after the exit makes it a winning day). Balance there but days short:
			// once today is a winning day, close for the rest of the day to keep it (the 5th winning day locks).
			if (r.PayoutSplit > 0 && !double.IsNaN(ai.PayoutBalance) && !ai.PayoutLocked)
			{
				bool money = ai.Value - ai.ExitCost >= ai.PayoutBalance + PassDollars;
				int days = ai.CycleWinDays + (ai.PayoutTodayWins ? 1 : 0);
				bool daysOk = r.PayoutWinDays <= 0 || days >= r.PayoutWinDays;
				if (money && daysOk)
				{
					ai.PayoutLocked = true; ai.PayoutLockCash = double.NaN; ai.PayoutDayStop = ""; ai.LockReason = "payout";
					Act(ai, "PAYOUT READY: value " + ai.Value.ToString("N2") + " less exit cost " + ai.ExitCost.ToString("N2") + " >= " + ai.PayoutBalance.ToString("N2")
						+ (r.PayoutWinDays > 0 ? ", winning days " + days + "/" + r.PayoutWinDays : "") + "; request " + ai.PayoutRequest.ToString("N2") + ", take home " + ai.PayoutTakeHome.ToString("N2"),
						CardSeverity.Critical, "Payout ready", "Request $" + ai.PayoutRequest.ToString("N0") + " now (you get $" + ai.PayoutTakeHome.ToString("N0") + "). The account is closed and locked until the payout leaves the balance; then a new cycle starts by itself." + ShadowNote());
					// v0.4.1: this request can be the one that moves the trader to Elite Live
					string lw = LiveMoveWarning(ai);
					if (lw.Length > 0) { Log(ai.Name + " LIVE MOVE warning: " + lw); RaiseCard(CardSeverity.Critical, ai.Name, "Before you request: Live move " + ShortName(ai.Name), lw, true, "livemove-" + ai.Name); }
				}
				else if (money && !daysOk && ai.PayoutTodayWins && ai.PayoutDayStop != dayKey && ai.PayoutDayStop != "override:" + dayKey)
				{
					ai.PayoutDayStop = dayKey; ai.LockReason = "payout-day";
					Act(ai, "PAYOUT DAY STOP: balance " + ai.Value.ToString("N2") + " (goal " + ai.PayoutBalance.ToString("N2") + ") and winning day " + days + "/" + r.PayoutWinDays + " (day " + ai.DayPnl.ToString("N2") + ")",
						CardSeverity.Warning, "Winning day banked", "The payout balance is reached and today is winning day " + days + " of " + r.PayoutWinDays + ". Closed for the rest of the day to keep both. Trade again next session." + ShadowNote());
				}
			}
			// v0.2.7: the drawdown buffer closes the account and switches it to micros only (it used to lock, with no
			// way back while the room stayed under the buffer). Full size again at MicroBackRoom, once flat.
			if (RulesOff) { }		// v0.5.0: no drawdown buffer stop and no micros only with the rules off
			else if (!ai.MicroOnly && !ai.LockedDrawdown && ai.DrawdownRoom <= DrawdownBuffer)
				GoMicro(ai, positions, now);
			// v0.3.0 room rule: with nothing full size open and less room than full size needs, micros only (nothing is closed;
			// an ES trade already open keeps running under its hard stop and the switch waits until it is over)
			// (v0.4.0: the room for these two is measured from the start-balance floor when that is higher than the firm's minimum)
			// (v0.4.13: a small account is micros only through AccountInfo.MicroOnly itself and never goes back to ES)
			else if (!ai.MicroOnly && !ai.IsLocked && RoomForSize(ai) < MicroBackRoom && !positions.Any(p => !IsMicro(p.Instrument)))
				GoMicroFlat(ai);
			else if (ai.MicroOnly && RoomForSize(ai) >= MicroBackRoom && !ai.SmallForced && positions.Count == 0)
				EndMicro(ai, "room" + FloorNote(ai) + " is " + RoomForSize(ai).ToString("N0") + " (" + MicroBackRoom.ToString("N0") + " or more) and the account is flat");
			if (!RulesOff && SmallAccount(ai) && smallNoted.Add(ai.Name))		// v0.4.13: once per engine start, what this account lives under
			{
				string lossText = NoMicroStops ? "For now MES has no stops (your rule, until a scale-out plan), so only the firm's liquidation, " + r.MaxDrawdown.ToString("N0") + " down, ends an MES trade."
					: "Its MES position has one stop " + MicroStopPoints.ToString("0.##") + " points from the first entry (v0.4.17), and no daily loss limit in MES.";
				Log(ai.Name + " SMALL ACCOUNT (" + r.MaxDrawdown.ToString("N0") + " drawdown): MES only, always. " + lossText + (r.ProfitTarget > 0 ? " No start-balance floor." : ""));
				RaiseCard(CardSeverity.Info, ai.Name, "MES only " + ShortName(ai.Name), "This account's drawdown is " + r.MaxDrawdown.ToString("N0")
					+ ", so it only ever trades MES: ES orders go to it as MES. " + lossText + ShadowNote(), false, "micro-" + ai.Name);
			}
			if (!double.IsNaN(ai.CapRoom) && ai.LockedCapDay != dayKey && ai.CapRoom <= CapDollarsShort)
			{
				ai.LockedCapDay = dayKey; ai.LockReason = "cap";
				Act(ai, "DAILY CAP: day P&L " + ai.DayPnl.ToString("N2") + " at cap " + ai.DailyCap.ToString("N2"), CardSeverity.Critical, "Daily cap reached", "Today is at " + ai.DailyCap.ToString("N0") + ". Any more would raise the consistency goal. Locked until the next trading day." + ShadowNote());
			}
			if (ai.OpenContracts > r.MaxMinis * 10)
				RaiseCard(CardSeverity.Critical, ai.Name, "Over the contract cap", ai.OpenContracts / 10.0 + " minis-equivalent open; cap is " + r.MaxMinis + ".", true, "cap-" + ai.Name);
			else ClearCard("cap-" + ai.Name);
			EnforceLock(ai, now);

			// ---- warnings ----
			if (!ai.IsLocked)
			{
				// micros only: the buffer is already behind; warn near the firm's own level instead (half the buffer)
				Warn(ai, !ai.MicroOnly && ai.DrawdownRoom - DrawdownBuffer <= WarnDollars, "near-dd", "Near the drawdown buffer", (ai.DrawdownRoom - DrawdownBuffer).ToString("N0") + " dollars of room left before micros only.");
				Warn(ai, ai.MicroOnly && ai.DrawdownRoom <= DrawdownBuffer / 2, "near-liq", "Near the firm's liquidation level", "Micros only, " + ai.DrawdownRoom.ToString("N0") + " dollars above the level where the firm closes the account.");
				Warn(ai, !double.IsNaN(ai.CapRoom) && ai.CapRoom <= WarnDollars, "near-cap", "Near the daily cap", ai.CapRoom.ToString("N0") + " dollars left today.");
				Warn(ai, !double.IsNaN(ai.TargetRoom) && ai.TargetRoom <= WarnDollars, "near-target", "Near the profit target", ai.TargetRoom.ToString("N0") + " dollars to go.");
			}
			TimeSpan toFlat = FlattenTimeFor(ai) - now.TimeOfDay;
			Warn(ai, ai.OpenContracts > 0 && toFlat > TimeSpan.Zero && toFlat <= TimeSpan.FromMinutes(5), "near-flat", "Flatten time in " + Math.Ceiling(toFlat.TotalMinutes) + " min", "Positions still open." + ShadowNote());

			ApplyCopyState(ai);
		}

		private static string ShadowNote() { return ShadowMode ? " (shadow mode: nothing was sent)" : ""; }

		/// <summary>A locked account stays flat, whoever trades it. Anything open or working on it after the lock (a hand
		/// trade on a watched account, or a flatten the firm did not take) is closed again, at most every 30 s, until the
		/// lock is cleared in the window.</summary>
		private static void EnforceLock(AccountInfo ai, DateTime now)
		{
			if (!ai.IsLocked || (ai.OpenContracts == 0 && ai.WorkingOrders == 0)) { ClearCard("relock-" + ai.Name); return; }
			if (now < ai.SuppressUntil || (now - ai.LastLockFlatten).TotalSeconds < 30) return;
			ai.LastLockFlatten = now;
			Log(ai.Name + " " + (ShadowMode ? "SHADOW would close again" : "closing again") + ": locked (" + ai.LockReason + ") but a position or order is on it");
			if (!ShadowMode) FlattenAccount(ai, "locked: " + ai.LockReason);
			RaiseCard(CardSeverity.Warning, ai.Name, "Locked: closed again " + ShortName(ai.Name), "This account is locked (" + ai.LockReason + ") and had a position or order on it, so it was closed again. Clear the lock in the window to trade it." + ShadowNote(), false, "relock-" + ai.Name);
		}

		/// <summary>v0.2.9: the drawdown buffer is a STOP (user, 2026-11-09: "once we have hit the $200 stop, switch to micros,
		/// there is no stop after that, just a blown account"). The account is closed, then trades micros only; nothing stops
		/// it again below this (the firm's liquidation is the end). A follower sits out the rest of the leader's trade and
		/// joins the next one in MES; a leader's followers copy its exit, as they copy any exit.</summary>
		private static void GoMicro(AccountInfo ai, List<Position> positions, DateTime now)
		{
			ai.MicroOnly = true;
			// v0.4.10 (the trader, 2026-12-03: "when i'm this low do not stop me out, blow the account when i'm this low and i'm
			// in the mes"): an account holding only micros (or nothing) is NOT closed at the buffer; the firm's liquidation is the end
			if (!positions.Any(x => x.MarketPosition != MarketPosition.Flat && !IsMicro(x.Instrument)))
			{
				Log(ai.Name + " at the buffer (room " + ai.DrawdownRoom.ToString("N2") + "): micros only, NOT closed (in MES nothing stops this account; the firm's liquidation is the end)");
				RaiseCard(CardSeverity.Warning, ai.Name, "At the buffer " + ShortName(ai.Name), "Only " + ai.DrawdownRoom.ToString("N0")
					+ " dollars above the firm's minimum. In MES nothing stops this account here (your rule), so the firm's liquidation is the end.", false, "micro-" + ai.Name);
				SaveState();
				return;
			}
			bool follower = !ai.IsLeader && !ai.Watch;
			if (follower) ai.SitOut = true;
			Log(ai.Name + " STOPPED at the buffer, MICROS ONLY: room " + ai.DrawdownRoom.ToString("N2") + " <= buffer " + DrawdownBuffer + (ShadowMode ? " (SHADOW: nothing closed)" : "; closing"));
			if (!ShadowMode) FlattenAccount(ai, "drawdown buffer stop: micros only from now on");
			RaiseCard(CardSeverity.Critical, ai.Name, "Stopped, micros only " + ShortName(ai.Name),
				"Only " + ai.DrawdownRoom.ToString("N0") + " dollars above the minimum balance: closed. From now on this account trades MES instead of ES"
				+ (follower ? " (it sits out the rest of this trade and joins the next one in MES)" : ai.IsLeader ? " (the followers copied the exit; they keep their own size)" : "")
				+ ". No stop after this: below here the firm's liquidation is the end. Full size again at " + MicroBackRoom.ToString("N0") + " of room, once flat." + ShadowNote(),
				true, "micro-" + ai.Name);
			SaveState();
			StopOut(ai, "The drawdown buffer stop closed the account at " + ai.DrawdownRoom.ToString("N0") + " of room", HandTraded(ai));		// v0.4.9: a follower's buffer stop ends only its own day		// v0.3.0: a stop-out ends the day
		}

		/// <summary>v0.3.0 room rule: nothing full size open and less room than a full-size hard stop needs. Micros only from
		/// here (nothing is closed); back to full size once flat with MicroBackRoom of room (EndMicro).</summary>
		private static void GoMicroFlat(AccountInfo ai)
		{
			ai.MicroOnly = true;
			double room = RoomForSize(ai);
			Log(ai.Name + " MICROS ONLY: room" + FloorNote(ai) + " " + room.ToString("N2") + " is under " + MicroBackRoom.ToString("N0") + " (one full-size hard stop would not leave enough)");
			RaiseCard(CardSeverity.Warning, ai.Name, "MES only " + ShortName(ai.Name), "Room" + FloorNote(ai) + " is " + room.ToString("N0") + ". ES needs " + MicroBackRoom.ToString("N0")
				+ " so one full stop can't end the account. Until then this account trades MES: Buy Mkt / Sell Mkt and your limit or stop orders go to MES. Back to ES by itself once flat with "
				+ MicroBackRoom.ToString("N0") + " of room." + ShadowNote(), false, "micro-" + ai.Name);
			SaveState();
		}

		/// <summary>v0.2.7: micros only is over (room back, or the trader ended it).</summary>
		private static void EndMicro(AccountInfo ai, string why)
		{
			ai.MicroOnly = false;
			microCancelled.RemoveWhere(k => k.StartsWith(ai.Name + "|", StringComparison.OrdinalIgnoreCase));
			foreach (Card c in cards.Where(c => c.Key == "micro-" + ai.Name && !c.Acked)) c.Acked = true;		// sticky: ClearCard leaves those
			ClearCard("microblock-" + ai.Name); ClearCard("microclose-" + ai.Name); ClearCard("microswap-" + ai.Name); ClearCard("near-liq-" + ai.Name);
			Log(ai.Name + " FULL SIZE again: " + why);
			RaiseCard(CardSeverity.Info, ai.Name, "Full size again " + ShortName(ai.Name), "Micros only ended: " + why + ". Full-size contracts are allowed again.", false, "micro-back-" + ai.Name);
			SaveState();
		}

		private static void Warn(AccountInfo ai, bool on, string key, string title, string detail)
		{
			string k = key + "-" + ai.Name;
			conditionKeys.Add(k);		// v0.4.16: a condition (can go quiet once dismissed)
			if (on) RaiseCard(CardSeverity.Warning, ai.Name, title, detail, false, k);
			else ClearCard(k);
		}

		// ================================================================ cards + log
		private static void RaiseCard(CardSeverity sev, string account, string title, string detail, bool sticky, string key)
		{
			RaiseCard(sev, account, title, detail, sticky, key, null);
		}

		private static void RaiseCard(CardSeverity sev, string account, string title, string detail, bool sticky, string key, string[] actions)
		{
			// Test mode: no cards at all, except the self test asking for a market move and a failed self test.
			if (TestMode && key != "selftest-market" && key != "selftest")
			{
				Log("(test mode, card hidden) " + sev + " " + account + " " + title + " | " + detail);
				return;
			}
			if (actions == null && QuietNow(key, sev, DateTime.Now)) return;		// v0.4.16: dismissed by the trader, still quiet
			Card existing = key == null ? null : cards.FirstOrDefault(c => c.Key == key && !c.Acked);
			if (existing != null)
			{
				// Same condition again (or back after clearing): update the card in place, no second sound.
				existing.Detail = detail; existing.Time = DateTime.Now;
				if (existing.Cleared) { existing.ClearedAt = DateTime.MinValue; Log("card again " + sev + " " + account + " " + title + " | " + detail); }
				return;
			}
			var c = new Card { Id = nextCardId++, Time = DateTime.Now, Severity = sev, Account = account, Title = title, Detail = detail, Sticky = sticky, Key = key, Actions = actions };
			cards.Add(c);
			while (cards.Count > 200) cards.RemoveAt(0);
			Log("card " + sev + " " + account + " " + title + " | " + detail);
			// v0.4.1: the listeners (the cards indicator's alert, the window) run after the engine lock is released, never inside
			// it: a listener that waited on a chart's thread while that chart waited on the engine would freeze both
			lock (pendingCardEvents) pendingCardEvents.Add(c);
		}

		private static readonly List<Card> pendingCardEvents = new List<Card>();

		/// <summary>v0.4.1: tells the card listeners about new cards, outside the engine lock (end of every tick, and after each
		/// order or position event). Inside the lock (an event NinjaTrader raised during one of the engine's own calls) it
		/// leaves them for the next pass.</summary>
		private static void FireCardEvents()
		{
			if (Monitor.IsEntered(sync)) return;
			List<Card> todo;
			lock (pendingCardEvents)
			{
				if (pendingCardEvents.Count == 0) return;
				todo = pendingCardEvents.ToList();
				pendingCardEvents.Clear();
			}
			Action<Card> h = CardRaised;
			if (h == null) return;
			foreach (Card c in todo) { try { h(c); } catch { } }
		}

		// The condition ended. The card is not acknowledged for the trader: it stays visible for CardLingerSeconds,
		// marked cleared, so a beep is never followed by an empty card list (2026-11-02 overnight: the stale card
		// cleared on the next quote, a second after its sound).
		private static void ClearCard(string key)
		{
			DateTime now = DateTime.Now;
			// v0.4.16: a key the engine clears is a condition; a quiet one starts counting its time away
			if (key != null)
			{
				conditionKeys.Add(key);
				QuietKey q;
				if (quietKeys.TryGetValue(key, out q) && q.ClearSince == DateTime.MinValue) q.ClearSince = now;
			}
			foreach (var c in cards.Where(c => c.Key == key && !c.Acked && !c.Sticky && !c.Cleared).ToList())
			{
				c.ClearedAt = now;
				c.Detail = c.Detail + "  Cleared " + now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + ".";
				if (CardLingerSeconds <= 0) c.Acked = true;
			}
		}

		public static void Log(string line)
		{
			string stamped = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + " " + line;
			lock (logTail)
			{
				logTail.Add(stamped);
				while (logTail.Count > 400) logTail.RemoveAt(0);
			}
			try
			{
				Directory.CreateDirectory(Path.Combine(Folder, "log"));
				File.AppendAllText(Path.Combine(Folder, "log", DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".txt"), stamped + Environment.NewLine, Encoding.UTF8);
			}
			catch { }
		}

		// ================================================================ persistence (plain key=value text)
		// v2 names: engine copies from builds before the supersede guard keep rewriting the old settings.txt and
		// state.txt until NinjaTrader restarts. Newer builds read and write these instead, so nothing older can
		// overwrite them. The old files are copied over once if the new ones do not exist yet.
		private static string SettingsPath { get { return Path.Combine(Folder, "settings.v2.txt"); } }
		private static string StatePath { get { return Path.Combine(Folder, "state.v2.txt"); } }

		private static void MigrateFile(string oldName, string newPath)
		{
			try
			{
				string old = Path.Combine(Folder, oldName);
				if (!File.Exists(newPath) && File.Exists(old)) { File.Copy(old, newPath); Log(oldName + " carried over to " + Path.GetFileName(newPath)); }
			}
			catch (Exception ex) { Log("migrate " + oldName + ": " + ex.Message); }
		}
		private static Dictionary<string, string> settingsRaw = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		private static Dictionary<string, string> stateRaw = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		// v0.4.5: a file that exists but could not be read is NEVER written over. 2026-12-01 12:10:17 the new build's read of
		// state.v2.txt collided with the old build saving it ("being used by another process"): it started with nothing and
		// saved that over the trader's history (winning days, best days, today's locks). Reads now share the file and retry
		// for about 3 s; if they still fail the file is left alone until NinjaTrader restarts, and a card says so.
		private static readonly HashSet<string> unreadable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		private static Dictionary<string, string> ReadKv(string path)
		{
			var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			Exception last = null;
			for (int attempt = 0; attempt < 25; attempt++)
			{
				if (!File.Exists(path) && attempt > 0) break;		// gone for good (or never there): nothing to protect
				if (!File.Exists(path)) { System.Threading.Thread.Sleep(120); continue; }	// File.Replace in flight: look again
				try
				{
					string text;
					using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
					using (var sr = new StreamReader(fs, Encoding.UTF8))
						text = sr.ReadToEnd();
					d.Clear();
					foreach (string raw in text.Split('\n'))
					{
						string line = raw.Trim();
						if (line.Length == 0 || line.StartsWith("#")) continue;
						int eq = line.IndexOf('=');
						if (eq <= 0) continue;
						d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
					}
					lock (unreadable) unreadable.Remove(path);
					if (attempt > 0) Log("read " + Path.GetFileName(path) + ": OK on try " + (attempt + 1));
					return d;
				}
				catch (Exception ex) { last = ex; System.Threading.Thread.Sleep(120); }
			}
			d.Clear();
			if (File.Exists(path))
			{
				lock (unreadable) unreadable.Add(path);
				Log("read " + Path.GetFileName(path) + " FAILED for 3 s (" + (last != null ? last.Message : "?") + "): it will NOT be written over until NinjaTrader restarts");
			}
			return d;
		}

		private static void WriteKv(string path, Dictionary<string, string> d, string header)
		{
			bool blocked;
			lock (unreadable) blocked = unreadable.Contains(path);
			if (blocked)
			{
				RiskSay("unreadable-" + path, "NOT saving " + Path.GetFileName(path) + ": it could not be read at start, and writing would erase it. Restart NinjaTrader.");
				RaiseCard(CardSeverity.Critical, "", "Copy trader can't save " + Path.GetFileName(path), "It could not read the file when it started, so it is not writing over it (that would erase your history). Restart NinjaTrader when you are flat.", true, "unreadable-" + Path.GetFileName(path));
				return;
			}
			try
			{
				var sb = new StringBuilder();
				sb.AppendLine("# " + header + " " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
				foreach (var kv in d.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
					sb.Append(kv.Key).Append('=').AppendLine(kv.Value);
				string tmp = path + ".tmp";
				File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
				if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
			}
			catch (Exception ex) { Log("write " + Path.GetFileName(path) + ": " + ex.Message); }
		}

		private static string F(double v) { return double.IsNaN(v) ? "" : v.ToString("R", CultureInfo.InvariantCulture); }
		private static double P(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }

		private static void LoadSettings()
		{
			settingsRaw = ReadKv(SettingsPath);
			string v;
			if (settingsRaw.TryGetValue("leader", out v)) leaderName = v;
			if (settingsRaw.TryGetValue("filter", out v)) AccountFilter = v;
			if (settingsRaw.TryGetValue("drawdownBuffer", out v) && !double.IsNaN(P(v))) DrawdownBuffer = P(v);
			if (settingsRaw.TryGetValue("microBackRoom", out v) && !double.IsNaN(P(v))) MicroBackRoom = P(v);
			if (settingsRaw.TryGetValue("warnDollars", out v) && !double.IsNaN(P(v))) WarnDollars = P(v);
			if (settingsRaw.TryGetValue("flattenTime", out v)) { TimeSpan t; if (TimeSpan.TryParse(v, CultureInfo.InvariantCulture, out t)) FlattenTime = t; }
			if (settingsRaw.TryGetValue("earlyFlattenTime", out v)) { TimeSpan t; if (TimeSpan.TryParse(v, CultureInfo.InvariantCulture, out t)) EarlyFlattenTime = t; }
			if (settingsRaw.TryGetValue("earlyCloseDays", out v))		// absent = the built-in default list; present but empty = none
				earlyCloseDays = new HashSet<string>(v.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0));
			if (settingsRaw.TryGetValue("shadow", out v)) ShadowMode = v != "0";
			if (settingsRaw.TryGetValue("testMode", out v)) TestMode = v == "1";
			if (settingsRaw.TryGetValue("chaseSeconds", out v) && !double.IsNaN(P(v))) ChaseSeconds = P(v);
			if (settingsRaw.TryGetValue("staleSeconds", out v) && !double.IsNaN(P(v)) && P(v) > 0) StaleSeconds = P(v);
			if (settingsRaw.TryGetValue("cardLingerSeconds", out v) && !double.IsNaN(P(v)) && P(v) >= 0) CardLingerSeconds = P(v);
			// v0.3.0 risk rules. Settings saved before them carry microBackRoom 500 (the old "back to full size"); the room
			// rule makes it 1,000 once, then the saved value is the trader's.
			if (settingsRaw.TryGetValue("hardStopPoints", out v) && !double.IsNaN(P(v)) && P(v) >= 0) HardStopPoints = P(v);
			if (settingsRaw.TryGetValue("secondContractRoom", out v) && !double.IsNaN(P(v)) && P(v) > 0) SecondContractRoom = P(v);
			if (settingsRaw.TryGetValue("stopDayAfterStop", out v)) StopDayAfterStop = v != "0";
			if (!settingsRaw.ContainsKey("riskVersion") && MicroBackRoom < 1000)
			{
				Log("risk rules: full size now needs 1,000 of room (was " + MicroBackRoom.ToString("N0") + ")");
				MicroBackRoom = 1000;
			}
			LoadRiskExtras();		// v0.4.0: daily loss limit, floor, all done, looser values waiting for tomorrow
			if (settingsRaw.TryGetValue("blown", out v))
			{
				blown.Clear();
				foreach (string item in v.Split(','))
				{
					string[] kv = item.Split('@');
					if (kv[0].Trim().Length > 0) blown[kv[0].Trim()] = kv.Length > 1 ? P(kv[1]) : double.NaN;
				}
			}
		}

		private static void LoadAccountSettings(AccountInfo ai)
		{
			string v;
			// A saved profile wins over the name guess, except "Unknown", which is never better than the guess.
			if (settingsRaw.TryGetValue(ai.Name + ".profile", out v)) { ProfileKind k; if (Enum.TryParse(v, out k) && k != ProfileKind.Unknown) ai.Profile = k; }
			if (settingsRaw.TryGetValue(ai.Name + ".size", out v)) { AccountSize s; if (Enum.TryParse(v, out s)) ai.Size = s; }
			if (settingsRaw.TryGetValue(ai.Name + ".payoutGoal", out v)) ai.PayoutGoal = P(v);
			if (settingsRaw.TryGetValue(ai.Name + ".payoutGoalMax", out v)) ai.PayoutGoalMax = v == "1";
			if (settingsRaw.TryGetValue(ai.Name + ".payoutDefaulted", out v)) ai.PayoutDefaulted = v == "1";
			if (settingsRaw.TryGetValue(ai.Name + ".watch", out v)) ai.Watch = v == "1";
			if (settingsRaw.TryGetValue(ai.Name + ".excluded", out v) && v == "1") { ai.Watch = true; Log(ai.Name + " was excluded: now watch (rules only). Every connected account is watched."); }
			ai.Excluded = false;
			if (settingsRaw.TryGetValue(ai.Name + ".profileConfirmed", out v)) ai.ProfileConfirmed = v == "1";
			if (settingsRaw.TryGetValue(ai.Name + ".ruleKey", out v)) ai.RuleKey = v;
			ai.Rules = RulesFor(ai);
		}

		private static void SaveSettings()
		{
			var d = new Dictionary<string, string>(settingsRaw, StringComparer.OrdinalIgnoreCase);
			d["leader"] = leaderName;
			d["filter"] = AccountFilter;
			d["drawdownBuffer"] = F(DrawdownBuffer);
			d["microBackRoom"] = F(MicroBackRoom);
			d["warnDollars"] = F(WarnDollars);
			d["flattenTime"] = FlattenTime.ToString();
			d["earlyFlattenTime"] = EarlyFlattenTime.ToString();
			d["earlyCloseDays"] = string.Join(",", earlyCloseDays.OrderBy(x => x, StringComparer.Ordinal));
			d["shadow"] = ShadowMode ? "1" : "0";
			d["testMode"] = TestMode ? "1" : "0";
			d["chaseSeconds"] = F(ChaseSeconds);
			d["staleSeconds"] = F(StaleSeconds);
			d["cardLingerSeconds"] = F(CardLingerSeconds);
			d["hardStopPoints"] = F(HardStopPoints);
			d["secondContractRoom"] = F(SecondContractRoom);
			d["stopDayAfterStop"] = StopDayAfterStop ? "1" : "0";
			d["riskVersion"] = "1";
			SaveRiskExtras(d);
			d["blown"] = string.Join(",", blown.Select(kv => kv.Key + "@" + F(kv.Value)));
			foreach (var ai in infos.Values)
			{
				d[ai.Name + ".profile"] = ai.Profile.ToString();
				d[ai.Name + ".size"] = ai.Size.ToString();
				d[ai.Name + ".payoutGoal"] = F(ai.PayoutGoal);
				d[ai.Name + ".payoutGoalMax"] = ai.PayoutGoalMax ? "1" : "0";
				d[ai.Name + ".payoutDefaulted"] = ai.PayoutDefaulted ? "1" : "0";
				d[ai.Name + ".excluded"] = ai.Excluded ? "1" : "0";
				d[ai.Name + ".watch"] = ai.Watch ? "1" : "0";
				d[ai.Name + ".profileConfirmed"] = ai.ProfileConfirmed ? "1" : "0";
				d[ai.Name + ".ruleKey"] = ai.RuleKey;
			}
			settingsRaw = d;
			WriteKv(SettingsPath, d, "EvansCopyTrader settings");
		}

		private static void LoadState()
		{
			stateRaw = ReadKv(StatePath);
			// v0.4.5: a one-time repair file next to the state (state.repair.txt): its values win, then it is renamed so it
			// applies once. Used 2026-12-01 to put back what the 12:10 read collision erased.
			string repair = Path.Combine(Folder, "state.repair.txt");
			if (File.Exists(repair))
			{
				Dictionary<string, string> fix = ReadKv(repair);
				foreach (var kv in fix) stateRaw[kv.Key] = kv.Value;
				try { File.Move(repair, Path.Combine(Folder, "state.repair.applied-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".txt")); }
				catch (Exception ex) { Log("state.repair.txt rename: " + ex.Message); }
				Log("state repaired from state.repair.txt: " + fix.Count + " value(s) put back");
			}
			LoadAllDone();
		}

		private static void LoadAccountState(AccountInfo ai)
		{
			string v;
			string p = ai.Name + ".";
			if (stateRaw.TryGetValue(p + "dayKey", out v)) ai.DayKey = v;
			if (stateRaw.TryGetValue(p + "dayStart", out v)) ai.DayStart = P(v);
			if (stateRaw.TryGetValue(p + "eodHigh", out v)) ai.EodHigh = P(v);
			if (stateRaw.TryGetValue(p + "peak", out v)) ai.Peak = P(v);
			if (stateRaw.TryGetValue(p + "bestDay", out v)) ai.BestDay = P(v);
			if (stateRaw.TryGetValue(p + "lockedPassed", out v)) ai.LockedPassed = v == "1";
			if (stateRaw.TryGetValue(p + "lockedDrawdown", out v)) ai.LockedDrawdown = v == "1";
			if (stateRaw.TryGetValue(p + "lockedCapDay", out v)) ai.LockedCapDay = v;
			if (stateRaw.TryGetValue(p + "lockReason", out v)) ai.LockReason = v;
			if (stateRaw.TryGetValue(p + "flattenedDay", out v)) ai.FlattenedDay = v;
			if (stateRaw.TryGetValue(p + "payoutRequested", out v)) ai.PayoutRequested = v == "1";
			if (stateRaw.TryGetValue(p + "cycleStart", out v)) ai.CycleStart = P(v);
			if (stateRaw.TryGetValue(p + "cycleWinDays", out v)) { int n; if (int.TryParse(v, out n)) ai.CycleWinDays = n; }
			if (stateRaw.TryGetValue(p + "cycleSkipDay", out v)) ai.CycleSkipDay = v;
			if (stateRaw.TryGetValue(p + "payoutsPaid", out v)) { int n; if (int.TryParse(v, out n)) ai.PayoutsPaid = n; }
			if (stateRaw.TryGetValue(p + "payoutLocked", out v)) ai.PayoutLocked = v == "1";
			if (stateRaw.TryGetValue(p + "payoutLockCash", out v)) ai.PayoutLockCash = P(v);
			if (stateRaw.TryGetValue(p + "payoutDayStop", out v)) ai.PayoutDayStop = v;
			if (stateRaw.TryGetValue(p + "microOnly", out v)) ai.MicroOnly = v == "1";
			if (stateRaw.TryGetValue(p + "microAsFull", out v))
				foreach (string mf in v.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)) if (mf.Trim().Length > 0) ai.MicroAsFull.Add(mf.Trim());
			if (stateRaw.TryGetValue(p + "sitOut", out v)) ai.SitOut = v == "1";
			if (stateRaw.TryGetValue(p + "stopDay", out v)) ai.StopDay = v;
			if (stateRaw.TryGetValue(p + "stopDayWhy", out v)) ai.StopDayWhy = v;
			if (stateRaw.TryGetValue(p + "floorArmed", out v))		// "0", or the start balance it was armed at
			{
				double fs = P(v);
				ai.FloorArmed = !double.IsNaN(fs) && fs > 1;
				ai.FloorStart = ai.FloorArmed ? fs : double.NaN;
				ai.FloorKnown = true;
			}
			// v0.2.7: a drawdown-buffer lock saved by an older build becomes micros only (that lock had no way out).
			// Liquidation and rejection locks also set LockedDrawdown but carry their own reason, so they stay locked.
			if (ai.LockedDrawdown && ai.LockReason == "drawdown")
			{
				ai.LockedDrawdown = false; ai.LockReason = ""; ai.MicroOnly = true;
				Log(ai.Name + " drawdown lock from an older build is now MICROS ONLY (full size again at room " + MicroBackRoom.ToString("N0") + ", once flat)");
			}
			// v0.2.4: a day key and start from an earlier day are kept. The day-roll code in Evaluate closes that
			// day from cash (end-of-day high, best day) and starts today. Wiping them here (as before) made every
			// restart on a new day a "first sight", so the old day was never closed and the end-of-day high
			// went stale: the drawdown floor on 2026-11-05 was $377 below the firm's.
		}

		private static void SaveState()
		{
			var d = new Dictionary<string, string>(stateRaw, StringComparer.OrdinalIgnoreCase);		// accounts off the roster keep their rows
			foreach (var ai in infos.Values)
			{
				string p = ai.Name + ".";
				d[p + "dayKey"] = ai.DayKey;
				d[p + "dayStart"] = F(ai.DayStart);
				d[p + "eodHigh"] = F(ai.EodHigh);
				d[p + "peak"] = F(ai.Peak);
				d[p + "bestDay"] = F(ai.BestDay);
				d[p + "lockedPassed"] = ai.LockedPassed ? "1" : "0";
				d[p + "lockedDrawdown"] = ai.LockedDrawdown ? "1" : "0";
				d[p + "lockedCapDay"] = ai.LockedCapDay;
				d[p + "lockReason"] = ai.LockReason;
				d[p + "flattenedDay"] = ai.FlattenedDay;
				d[p + "payoutRequested"] = ai.PayoutRequested ? "1" : "0";
				d[p + "cycleStart"] = F(ai.CycleStart);
				d[p + "cycleWinDays"] = ai.CycleWinDays.ToString(CultureInfo.InvariantCulture);
				d[p + "cycleSkipDay"] = ai.CycleSkipDay;
				d[p + "payoutsPaid"] = ai.PayoutsPaid.ToString(CultureInfo.InvariantCulture);
				d[p + "payoutLocked"] = ai.PayoutLocked ? "1" : "0";
				d[p + "payoutLockCash"] = F(ai.PayoutLockCash);
				d[p + "payoutDayStop"] = ai.PayoutDayStop;
				d[p + "microOnly"] = ai.MicroOnly ? "1" : "0";
				d[p + "microAsFull"] = string.Join(";", ai.MicroAsFull);
				d[p + "sitOut"] = ai.SitOut ? "1" : "0";
				d[p + "stopDay"] = ai.StopDay;
				d[p + "stopDayWhy"] = ai.StopDayWhy;
				if (ai.FloorKnown) d[p + "floorArmed"] = ai.FloorArmed && !double.IsNaN(ai.FloorStart) ? F(ai.FloorStart) : "0";		// absent until judged once: an older end-of-day high counts then
			}
			SaveAllDone(d);		// v0.4.0
			stateRaw = d;
			WriteKv(StatePath, d, "EvansCopyTrader state");
		}
	}
}
