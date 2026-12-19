# EvansCopyTrader: specification

> **Published as written on 2026-11-01**, before any engine code existed. It is kept unchanged as the design record;
> what was built differs in places (Tradeify Select and per-firm rule tables were added, `settings.json` / `state.json`
> became key=value text files, the trader's own risk rules came later; news-window enforcement, the execution export, the
> activity reminder and the limit alert were never built). See [HISTORY.md](HISTORY.md) and
> [ARCHITECTURE.md](ARCHITECTURE.md). The firm's numbers below are as read from Take Profit Trader's public help
> center on that day, restated in the project's own words; check the firm's help center for its current rules.

Version 0.1, 2026-11-01. Status: draft for sign-off. Nothing here is built yet.

EvansCopyTrader is a NinjaTrader 8 AddOn that copies one leader account's trading to every
other connected prop-firm account, keeps every account inside the firm's rules, notices and
repairs any account that stops following, and tells the trader what it did. It replaces the
mirror and eval-goal features that grew inside AccountCycleButton. The button and hotkey
stay; they become a thin client of this engine.

The firm is Take Profit Trader (TPT), connected through Tradovate. Every rule number below
comes from TPT's help center as read on 2026-11-01; the article links are listed at the end
so they can be re-checked when TPT changes something.

---

## 1. Goals and non-goals

Goals

- One leader account. Every order the trader places on the leader is reproduced on every
  follower at the same size and instrument, flagged as a manual order.
- No account is ever left out of step with the leader for more than a few seconds without the
  engine either fixing it or raising a card that says why it couldn't.
- No account ever breaks a TPT rule the engine can see coming: drawdown, profit target,
  consistency, contract cap, the 4:55 PM ET close, prohibited news, counter positions.
- The trader always knows the state of every account at a glance, and can read afterwards
  exactly what the engine saw and did.
- Payout tracking per PRO account: buffer progress, withdrawable amount, a payout goal.

Non-goals

- No size ratios, no instrument mapping. Same size, same instrument, everywhere.
- No strategy logic. The engine never decides to enter a trade.
- No Sim or Playback accounts in the roster, ever.
- No support for other firms in version 1. Profiles are written so a second firm can be
  added later.

---

## 2. Architecture

- **AddOn, not an indicator.** `NinjaTrader.NinjaScript.AddOnBase`, loaded once per
  NinjaTrader process. It starts with NinjaTrader, owns its state, and does not depend on any
  chart being open. This removes the stale-instance and two-engines problems of
  AccountCycleButton.
- **One engine.** A static singleton inside the AddOn. There is nothing to elect and no
  heartbeat lock.
- **Thin chart client.** AccountCycleButton keeps the account button and Ctrl+Shift+8 and
  talks to the engine to learn the leader and the account list. Its mirror and goal code is
  removed once the engine is trusted.
- **Monitor window.** A NinjaTrader tab window (New > EvansCopyTrader) with the account grid,
  the cards, the buttons and the log.
- **Persistence.** `Documents\NinjaTrader 8\EvansCopyTrader\`: `settings.json` (profiles,
  per-account overrides, leader), `state.json` (locks, day starts, learned commissions,
  acknowledged cards), `log\YYYY-MM-DD.txt` (every event and action), and
  `executions\YYYY-MM-DD.json` (the export for the trade journal).
- **Threads.** All account events arrive on NinjaTrader threads; the engine queues them and
  processes on one worker so order handling is serial. UI updates go through the window's
  dispatcher. Every order operation is wrapped so one failure never stops the loop.

---

## 3. Accounts and roster

- **Discovery.** `Account.All` filtered to accounts whose connection is connected, excluding
  names starting with `Sim` or `Playback`. TPT accounts that are blown fall off the
  connection, so the roster follows the connection and needs no manual pruning. A name
  filter (optional) can still exclude accounts.
- **Leader.** The account selected in Chart Trader on the chart the trader is clicking on,
  unless the trader pins a leader in the monitor window. Changing the leader while any
  account has a position is refused with a card.
- **Roles.** Leader, follower, excluded. Excluded accounts are visible in the grid but never
  receive orders or fixes.
- **Profile per account.** Test, PRO, PRO+, PRO+ Development, or Custom, with the account
  size (25K, 50K, 75K, 100K, 150K). The profile fills every rule number; each can be
  overridden per account. The engine guesses the profile from the account name where the
  name makes it obvious and asks otherwise.
- **Health states.** `Connected`, `Copying`, `Paused`, `Locked (reason)`, `Drifting (reason)`,
  `Unreachable`. One state per account, shown as the row color.

---

## 4. Replication

Everything the leader does is reproduced on each follower. Rules:

1. **What is copied.** Market, limit, stop market, stop limit and MIT orders; ATM brackets
   and OCO links (OCO re-created per account); order moves (price, size); cancels. Every
   order the engine sends carries `OrderEntry.Manual`. Copies are named `Copy` with the
   leader's order id in the name so they are recognizable on restart.
2. **Linked sets.** The leader order and its copies form a set. Moving any member moves the
   rest; hand-cancelling a copy cancels the set; the set keeps one agreed price and size. A
   change the engine itself sent is remembered so its own echo is never treated as a user
   move.
3. **Entries.** Copied the moment the leader order is accepted. A market entry is copied at
   once; resting orders are copied once they carry an order id.
4. **Exits.** An order against the leader's position is an exit. It is copied to followers
   that hold a position, capped at their size, and queued for followers still waiting on
   their entry. When the leader goes flat, followers still holding the instrument are
   flattened at market after a short delay (default 2 s) and their copied exit orders are
   cancelled; resting entries stay unless the leader cancelled them.
5. **Chase.** When the leader (or any member) fills a resting order and other members have
   not filled after `ChaseSeconds` (default 3), the unfilled copies are cancelled first and a
   market order for the unfilled remainder is sent only after the cancel is confirmed. No
   confirmation within 10 s raises a card and sends nothing blind.
6. **Partial fills.** A follower partially filled is treated as a drift of the remaining
   size and handled by reconciliation, not by a second copy.
7. **Direction lock (TPT Rule 6).** The engine never sends an order that would leave any
   two accounts, including the leader, holding opposite positions in the same product
   family (ES/MES, NQ/MNQ, YM/MYM, RTY/M2K and the rest of TPT's related list). A leader
   reversal is handled as: flatten all followers at market, then copy the new entry. The
   spec assumes the trader does not use Chart Trader's Reverse button; with it, the leader
   is on the other side for the second or two the follower flattens take.
8. **Contract cap.** A copy that would take a follower past its profile's cap is refused,
   logged, and raises a card. The leader is not stopped; the trader decides.
9. **Locked accounts** receive nothing. **Paused** accounts receive nothing and are not
   reconciled until resumed.
10. **Not copied.** Orders on accounts outside the roster; anything the engine itself sent.

---

## 5. Reconciliation: keeping followers in step

This is the part AccountCycleButton lacks. Every `ReconcileSeconds` (default 3) and after
every order event, for each follower:

- **Truth.** The follower should hold the leader's position (same instrument, side, size)
  and the same working orders (type, side, price, size), allowing for the leader's position
  being in transition for up to `TransitionSeconds` (default 5) after a leader event.
- **Drift** is any difference after the transition window: missed entry, missed exit,
  partial fill, extra position from a hand trade, missing or extra working order, rejected
  copy.
- **Fix** means make it match: market order for the position difference, create or cancel
  working orders to match, in that order. Fix orders are named `Fix` and are manual.
- **Policy.** Fix is the default for every account. The engine does not fix when the
  account is locked, paused, unreachable, inside a PRO news window, or after the daily
  flatten time; it fixes the moment the condition clears.
- **Escalation.** A fix that is rejected or does not fill within `FixRetrySeconds`
  (default 5) is retried up to `FixRetries` (default 3), then the account goes to
  `Drifting` with the reason and a sticky card. The engine keeps checking and fixes it
  when it can.
- **Startup.** On load the engine adopts what it finds: existing positions and `Copy` orders
  are matched to the leader from their names, the first reconcile runs after the connection
  has been stable for `ConnectStableSeconds`, and accounts that match simply resume. Accounts
  that do not match are fixed like any other drift, with one card saying what was done.
  Section 10a has the full behavior for drops and restarts.

---

## 6. Rule engine

Each account carries its profile's rules. Each rule has a state (ok, warning, hit) and a
distance to the line. Hitting a rule locks the account: flatten at market, cancel all
working orders, refuse every order and fix until the lock clears. Lock reasons and clear
conditions:

| Lock | Clears |
| --- | --- |
| Passed the Test target | never (the account is done) |
| Daily consistency cap (Test) | next trading day |
| Drawdown buffer | never automatically; trader clears it after review |
| News window (PRO, PRO+) | end of the window |
| Daily close | next trading day |
| Contract cap | not a lock; the copy is refused |

**Trading day.** TPT's day runs 6 PM ET to 5 PM ET, so the day rolls at 16:00 Mountain. The
engine's day-start values are taken at the roll.

### 6.1 Take Profit Trader numbers

| Size | Test target | Max drawdown | Contracts (mini / micro) | PRO buffer (balance to reach before withdrawing) |
| --- | --- | --- | --- | --- |
| 25K | 1,500 | 1,500 | 3 / 30 | 26,500 |
| 50K | 3,000 | 2,000 | 6 / 60 | 52,000 |
| 75K | 4,500 | 2,500 | 9 / 90 | 77,500 |
| 100K | 6,000 | 3,000 | 12 / 120 | 103,000 |
| 150K | 9,000 | 4,500 | 15 / 150 | 154,500 |

Contract caps are the same on Test and PRO. Micros count at 10 per mini.

### 6.2 Drawdown, three models

- **Test: end-of-day trailing.** Minimum Account Balance = highest end-of-day balance minus
  max drawdown, trailing up at each day roll until it reaches the starting balance, then
  fixed. TPT liquidates the moment balance (realized or unrealized) touches it.
- **PRO: intraday trailing.** Minimum = peak balance including unrealized gains, minus max
  drawdown, trailing in real time until it reaches the starting balance, then fixed.
- **PRO+ and PRO+ Development: end-of-day trailing from a 0 start.** Minimum starts at minus
  the drawdown and trails up with realized end-of-day profit until it reaches 0.

The engine computes the minimum itself from balance and live unrealized P&L and flattens
and locks at `DrawdownBuffer` (default 200 dollars) above it. It also reads the broker's
own liquidation level where Tradovate exposes it and shows both; if they disagree by more
than the buffer, a card says so.

### 6.3 Profit target (Test)

Value at or above the target plus `PassTicks` (default 2 ticks of profit) flattens and locks
the account for good. Value = cash plus unrealized from live prices, as in AccountCycleButton.

### 6.4 Consistency (Test only)

TPT: the best day must stay below 50% of total net profit at pass time, otherwise the
target rises to more than twice the best day. Engine policy: a fixed daily cap of
`ConsistencyPct` (default 49%) of the target, flattened `CapTicksShort` (default 3 ticks)
before it is reached, so a pass at the target is always consistent. The window shows the
real consistency percentage and the adjusted target as TPT would compute it. PRO and PRO+
have no consistency rule and the cap is off for them.

### 6.5 Daily close

TPT closes positions at 4:55 PM ET (2:55 PM Mountain). The engine flattens every account
and cancels every working order at `FlattenTime` (default 14:53 chart time) and refuses
entries until the next day roll. Holiday early closes come from an editable list; the day
before a listed early close a card reminds the trader, and `FlattenTime` for that day is the
list's time minus two minutes.

### 6.6 Prohibited news (PRO, PRO+, PRO+ Development)

TPT: out of all positions and all working orders one minute before, during and one minute
after FOMC statements (not speakers or minutes), Non-Farm Payrolls, and CPI. Engine: events
matched from the ForexFactory calendar feed by title (FOMC Statement, Non-Farm Employment
Change, CPI m/m and Core CPI m/m) plus an editable list of manual windows. At
`NewsLeadSeconds` (default 90) before, every PRO-type account is flattened and cleared of
orders and locked; the lock clears `NewsTrailSeconds` (default 90) after. Test accounts
ignore the calendar. A card appears 10 minutes before each window.

### 6.7 Limit up and down

Alert only: a card when the instrument's price is within `LimitAlertPct` of a CME limit.
Not automated in version 1.

### 6.8 Activity

PRO and PRO+ must trade at least one round trip per calendar week. A card on Thursday
morning for any such account that has not.

### 6.9 Payouts (PRO, PRO+)

- **Buffer.** A PRO account can withdraw once balance reaches starting balance plus max
  drawdown (the table above). The grid shows buffer progress and the amount above it.
- **Withdrawable now** = amount above the buffer, times the split (PRO 80%, PRO+ 90%),
  minus the 50 dollar fee if the wallet withdrawal would be 250 or less.
- **Payout goal.** The trader enters a goal per account (an amount or a date). The grid shows
  distance to it in dollars and, from the last 20 trading days, a rough days-to-goal.
- **Requests must be flat.** TPT's automated PRO payout is denied if any position or
  working order is open. A "Ready to request" flag turns on when the account is flat, above
  buffer, and outside a news window.
- Payouts are daily with no waiting period and no maximum. The engine does not submit
  payout requests; it only tells the trader when and how much.

### 6.10 Commissions

Learned per account and instrument from the first fill: the realized P&L on a one-lot
entry shows the one-way fee. Seed values: MES 0.75 one way, 1.50 round trip; ES 2.25 one way
if not learned. All P&L in the window and the export is net of commissions.

---

## 7. Alerts: cards

Modelled on the RedNewsLines cards: a flat card in the chart corner (and in the monitor
window), colored edge by severity, title, one detail line, and buttons.

- **Info** (clears itself): follower back in sync; news window ended; commissions learned.
- **Warning** (clears itself or after acknowledge): approaching a line (within
  `WarnDollars` of drawdown, cap or target); news window in 10 minutes; flatten time in
  5 minutes with positions on; copy refused by the contract cap; Thursday activity reminder.
- **Critical** (sticky until acknowledged, with sound): account locked and why; engine
  flattened something on its own; follower drifting and not fixable; fix rejected; engine
  stopped; broker liquidation level disagrees with the engine's.
- **Not a card.** A connection drop, however long. The grid shows `Unreachable` and the
  footer shows the time since the drop; see section 10a.

Acknowledge records who, when, and the state at the time in the log. A bell count on the
window shows unacknowledged cards. Sounds use NinjaTrader's alert sounds and are
selectable per severity.

---

## 8. Monitor window

Grid, one row per account:

`Account | Role | Profile | State | Position | Working orders | Day P&L (net) | Value |
Drawdown room | Target room | Cap room (Test) | Buffer progress (PRO) | Withdrawable |
Payout goal | Sync | Last event`

Buttons: Flatten all, Pause copying, Resume, Sync now, Clear lock (with confirmation), Set
leader, Edit profiles, Open log. The leader row is marked. Row color = state. A footer shows
the next news window and the daily flatten countdown.

---

## 9. Export

At the day roll and at shutdown, `executions\YYYY-MM-DD.json`: every execution with
account, instrument, side, size, price, time, commission, the order's name (Copy, Fix,
Chase, Flatten) and the leader order id it belongs to. This is the input for the trade
journal; the journal treats the leader's trades as the decisions and the followers as
copies unless the trader asks otherwise.

---

## 10. Failure cases and required behavior

Each of these gets a scripted test on Sim accounts (Sim101 as leader, Sim201 and Sim301 as
followers) before the engine touches a live account.

| Case | Required behavior |
| --- | --- |
| Follower rejects an entry (margin, lock, rule) | Leader and others continue; follower marked Drifting; fix attempted when allowed; card |
| Partial fill on one follower | Remaining size fixed at market after the transition window |
| Follower disconnected at leader entry | Unreachable; nothing sent; fixed on reconnect; card if positions open |
| Follower disconnected at leader exit | Same; critical card because a position is open and unmanaged |
| NinjaTrader restart with positions open | Adopt everything; send nothing until Sync now |
| Chart reload, second chart, second NinjaTrader | One engine; the client re-attaches; nothing duplicates |
| Duplicate or stale order events | Orders keyed by account plus order id; pending-change memory; echoes ignored |
| ATM moves a leader stop mid-change | Set converges to the latest leader value; no ping-pong |
| Trader hand-trades a follower | Drift detected; fixed to the leader; card says a hand trade was undone |
| Follower hits cap or drawdown mid-trade | That account flattened and locked; others continue |
| Follower passes the Test mid-trade | Flattened at the target, locked for good; others continue |
| Leader flat, follower exit rejected | Retry, then market, then critical card |
| News window with positions on (PRO) | Flattened and cleared at lead time; locked through the window |
| Leader reversal | Followers flattened first, then entered; warning about the Reverse button |
| Leader flips while a chase is in flight | Direction lock cancels the chase before it can oppose the leader |
| Contract cap would be exceeded | Copy refused; card; leader unaffected |
| Session close with positions on | Flattened at FlattenTime; no entries until the roll |
| Holiday early close | Earlier FlattenTime from the list; reminder card the day before |
| Contract roll | Instrument taken from the leader order each time; no stale symbol |
| Frozen data feed | Unrealized P&L marked stale after 10 s without a tick; drawdown rule pauses with a card rather than acting on stale numbers |
| Chase cancel never confirms | No market order; critical card |
| Fix order rejected three times | Drifting, sticky card, keep trying |
| Leader changed while positions open | Refused |
| Account vanishes from the connection (blown) | Removed from the roster; sticky card |

---

## 10a. Connection loss and restarts

The engine never trusts its memory of events. Truth is always the current snapshot of
positions and working orders on each account, read fresh after any interruption, and copies
are named so they can be re-linked to the leader's orders without any history. Everything
the engine needs to continue (locks, day-start values, linked sets, learned commissions,
acknowledged cards) is written to `state.json` every `StatePersistSeconds` (default 15) and
on every lock or flatten, so a restart picks up where it left off.

**The principle: pick up where it left off, quietly.** Positions and resting orders live at
the broker, not in the engine, so a drop does not change them. The expected state after any
interruption is "everything exactly as it was", and in that case the engine resumes copying
with nothing more than a log line. It acts only on a real difference, and it raises a card
only when it did something or could not do something. No sticky alarms for the drop itself.

**Three kinds of interruption, all handled the same way**

1. **Brief drop, connection comes back on its own.** All TPT accounts share the Tradovate
   connection, so they usually drop together. While down the engine sends nothing and marks
   the accounts `Unreachable` in the grid; the footer shows how long it has been down. When
   the connection returns it waits `ConnectStableSeconds` (default 10) so it is not reacting
   to a flap, re-reads every account, and compares to the leader. All matching: resume,
   log line, done. Something different: fix it, the same way as any other drift, and one
   card says what was fixed.
2. **Long drop, or the trader restarts NinjaTrader.** Identical. The engine reloads its state
   from disk, re-reads the accounts, resumes if they match, fixes if they do not. There is no
   confirmation step; a restart is not an emergency.
3. **Computer restart or crash.** Identical. `state.json` is written atomically (temp file
   then rename) so a crash mid-write cannot corrupt it.

**Rules that act on return, because they are rules, not reactions to the drop**

- Past the flatten time: flatten and cancel everything, now.
- Inside a PRO news window: flatten and cancel every PRO-type account, now, and raise a card
  that the window may already have been violated.
- Beyond the drawdown buffer, or past a Test target or cap: lock that account, now.
- A follower holding a position with no working stop while the leader has one: copy the
  leader's stop, now. A position that stays unprotected for more than `UnprotectedSeconds`
  (default 10) at any time, drop or not, is a critical card.

**What the engine cannot do while down**

- It cannot send an exit. If the leader's stop fills at the broker during the drop and a
  follower's copied stop was never placed (the drop hit between the entry copy and the stop
  copy), that follower is unprotected until reconnect. The protective-stop rule above closes
  that gap on return, and that is one of the few cases that earns a card.
- It cannot see unrealized P&L, so the drawdown rule pauses rather than acting on stale
  numbers. TPT's own liquidation still runs at the broker.

**Cards during and after an interruption, the complete list**

- None for the drop itself. The grid state and the footer timer are the only sign.
- One card on return if a fix was sent, listing the fixes.
- One card on return if a fix could not be sent (rejected, account gone).
- One card if a rule acted on return (flatten time passed, news window, drawdown, target).
- One card if a position came back unprotected and a stop was copied for it.

**Only one side drops.** If the leader drops and followers stay up, copying pauses and
followers are left exactly as they are; their stops stay at the broker. If one follower
drops while the leader trades, that follower misses the trades and is fixed at market on
return, whatever the leader's price is by then. The card shows the price difference between
the leader's fill and the fix so the trader knows what the delay cost.

**Day roll during an outage.** Day-start values come from `state.json`; if the outage spans
the 16:00 roll, the new day's start is taken at reconnect and marked approximate in the grid
until the next roll. TPT computes its own numbers regardless.

**Flapping.** A connection that drops and returns repeatedly is treated as down until it has
been stable for `ConnectStableSeconds`. Repeated flaps raise one card, not one per flap.

Added to the failure table:

| Case | Required behavior |
| --- | --- |
| Brief drop, no positions | Pause, silent reconcile on return, log line |
| Brief drop, positions open, all still matching on return | Pause, resume, log line, no card |
| Brief drop, something changed on return | Fix it like any drift; one card listing the fixes |
| NinjaTrader restart, positions open | Reload state, re-read accounts, resume if matching, fix if not; no confirmation step |
| Computer restart | Same as NinjaTrader restart; state restored from disk |
| Drop between entry copy and stop copy | Stop copied on return; unprotected-position card |
| Drop spanning the flatten time | Flatten everything on return |
| Drop spanning a PRO news window | Flatten PRO accounts on return; possible-violation card |
| Only the leader drops | Copying paused; followers untouched; card |
| Only a follower drops | Fixed at market on return; card with the price difference |
| Connection flapping | Treated as down until stable; one card |
| Drop spanning the day roll | Day start re-taken at reconnect, marked approximate |

---

## 11. Test plan

1. Unit tests for the rule engine with recorded balance sequences (Test EOD trailing, PRO
   intraday trailing, PRO+ from 0, consistency math, buffer math).
2. Sim scenarios for every row of sections 10 and 10a, run with the Simulated Data Feed;
   each has a script of trader actions and an expected log. Connection scenarios are run by
   disconnecting the Sim connection from the Control Center at the scripted moment.
3. A week of shadow mode on live accounts: the engine runs with copying and fixing
   disabled, logs what it would have done, and the trader compares it to what
   AccountCycleButton did.
4. Live on evals first, PRO accounts last.

---

## 12. Migration and phases

1. **Spec sign-off.** This document.
2. **Skeleton.** AddOn, roster, monitor window, rule engine with profiles, cards, log. No
   orders sent. Runs beside AccountCycleButton.
3. **Replication.** Port the mirror logic from AccountCycleButton onto the engine, with the
   direction lock and manual flag. Sim tests.
4. **Reconciliation and chase.** Drift detection and fixes. Sim tests, then shadow mode.
5. **News, close, payouts, export.**
6. **Cut over.** AccountCycleButton loses mirror and goal code and becomes the button.

---

## 13. Assumptions agreed on 2026-11-01

- Protective exits by the engine (drawdown buffer, cap, flatten time, news) are acceptable
  on PRO accounts; every order is flagged manual.
- The trader does not use Chart Trader's Reverse button.
- Drawdown buffer 200 dollars; news lead and trail 90 seconds; consistency cap fixed at 49%
  of target; daily flatten 14:53 Mountain.
- Contract caps identical on Test and PRO; PRO has no consistency rule.

Open: whether to let the engine request TPT payouts (not in version 1); whether the
holiday list should pull from CME automatically (manual list in version 1).

---

## 14. Settings reference

| Setting | Default | Scope |
| --- | --- | --- |
| Leader | Chart Trader selection | engine |
| Account filter | empty | engine |
| ReconcileSeconds | 3 | engine |
| TransitionSeconds | 5 | engine |
| ChaseSeconds | 3 | engine |
| FixRetrySeconds / FixRetries | 5 / 3 | engine |
| FlattenTime | 14:53 | engine, per-day override from the holiday list |
| DayRollHour | 16 | engine |
| Profile, Size | guessed from name | account |
| DrawdownBuffer | 200 | account |
| PassTicks | 2 | Test account |
| ConsistencyPct / CapTicksShort | 49% / 3 | Test account |
| NewsLeadSeconds / NewsTrailSeconds | 90 / 90 | PRO-type accounts |
| Payout goal | none | PRO-type accounts |
| WarnDollars | 300 | account |
| StatePersistSeconds | 15 | engine |
| ConnectStableSeconds | 10 | engine |
| UnprotectedSeconds | 10 | engine |
| Sounds per severity | NinjaTrader defaults | engine |

---

## 15. Sources (TPT help center, read 2026-11-01)

- Test rules 1 to 6: articles 15169070804125, 15169066911133, 15170265979165,
  15170347090461, 15170316538013, 30331694826909
- PRO account rules and drawdown: 15171769361053, 15171820366109, 15171895352733
- Withdrawals and payouts: 15172219527581, 37697356049949, 15172253980061,
  15172354954525, 15172296875165, 15171937376029
- PRO+ and PRO+ Development: 15171929948829, 15171978600349, 36429526878237
- Permitted products: 15172629238301

Prefix: https://takeprofittraderhelp.zendesk.com/hc/en-us/articles/
