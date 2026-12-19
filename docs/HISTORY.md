# History: from a chart button to a process-wide engine

The copier began as one feature of a chart indicator on 2026-10-30. Two days later the spec for its replacement was written, and the replacement was built and self-tested the same day. It went live the day after that, on the trader's prop-firm accounts, and was changed again on more than a dozen days over the next six weeks. The file headers record nearly every version with the incident that caused it; this page puts them in order.

| Generation | When (2026) | Shape | Why it changed |
|---|---|---|---|
| **AccountCycleButton** v1.0–v1.8.2 | Oct 30 | A chart indicator: account button and hotkey, then an eval-goal monitor, then a peer-to-peer mirror | Per-chart instances could run two copiers, and nothing repaired an account that stopped following |
| **EvansCopyTrader** v0.1–v0.2.14 | Nov 1–17 | An add-on singleton: replication, reconciliation, firm rules, cards, self test | Not replaced: the same engine continued, and the trader asked for their own risk rules on top |
| v0.3.0–v0.4.19 | Nov 17 – Dec 15 | The trader's own risk rules added (`CopyRisk.cs`) | The trader decided to trade without them |
| **v0.5.0** | Dec 15 | The copier, the firm rules, and two rules of the trader's own | (this copy) |

Dates are the trader's local time (US Mountain). Account names in quotes from the code are replaced with fakes, and amounts from the trader's own accounts are left out.

**Sources.**
- The file headers, and two rollback folders of backed-up source files (made on 2026-12-15 and 2026-12-18).
- The self-test reports.
- The notes kept during development, and the development transcripts (which survive from 2026-11-18 on).

---

## 0. Before: AccountCycleButton (October 30)

[`AccountCycleButton.cs`](../src/Indicators/AccountCycleButton.cs) started as a small convenience: a button on the chart showing the last six characters of the Chart Trader account. A click, or Ctrl+Shift+8 for an external macro, switches to the next connected live account. The hotkey is caught with a `WM_KEYDOWN` hook on the chart window, because WPF's key events didn't fire there. Its header lists 18 versions after the first (v1.1.0 to v1.8.2), and the last of them is dated 2026-10-30. The features grew in this order:

- **An eval-goal monitor (v1.2–v1.8).**
  - Account value is cash plus unrealized profit, computed from live prices. At the evaluation's pass goal the account is flattened and locked for good, and every order that appears on it is cancelled.
  - **v1.6:** the firm's consistency rule added a daily cap.
  - **v1.8:** the trader dropped the resting limit orders in favor of market flattens ("I don't want limit orders on both dots, just exit automatically").
- **A peer mirror (v1.3–v1.8.2).** Every account in the group is a peer: an order on any of them is copied to the others. Several ideas the add-on kept were worked out here:
  - copies keyed by account and order id, because NinjaTrader replaces the `Order` object after a change;
  - linked sets with one agreed price, and memory of the engine's own changes;
  - the chase that cancels first and only then goes to market;
  - closing followers two seconds after the source goes flat;
  - flagging every order `OrderEntry.Manual` (v1.8.2).

**What broke it.**
- **The design itself.** Every chart carrying the indicator is an instance. One of them is elected the "engine" through a static field, later a 3-second heartbeat. A recompile or a chart reload could leave an old instance running beside the new one, and the trader's output window then showed every event twice (v1.5.1, v1.8.1).
- **No repair.** The mirror only copied events. A follower that missed one simply stayed different. The spec put it plainly: reconciliation "is the part AccountCycleButton lacks".

On 2026-11-01 the trader asked for a purpose-built copier: "bullet proof", aware of accounts that stop following.

## 1. The spec (November 1)

[SPEC.md](SPEC.md) was written as a draft for sign-off before any engine code. Its main decisions:

- **An add-on, not an indicator.** One static engine per NinjaTrader process, which "removes the stale-instance and two-engines problems".
- **One leader, same size, same instrument.** No ratios and no instrument mapping. Sim and Playback accounts are never in the roster.
- **Fixing by default.** Any difference from the leader that outlives a transition window is fixed at market, with retries and escalation.
- **Firm rules for Take Profit Trader.** Three drawdown models, the profit target, consistency, contract caps, the 4:55 PM ET close, news windows and counter positions.
- **Cards** for alerts, modeled on a news-alert indicator the trader already used.
- **Thirty-six failure cases**, each with its required behavior, and a plan: Sim scenarios first, then a shadow week on live accounts, then evaluations, and funded accounts last.

The trader agreed the open assumptions the same day (§13): a $200 drawdown buffer, 90-second news margins, the consistency cap at 49% of the target, and the daily flatten at 14:53 Mountain.

**Not all of the spec was built.** Rule rows carry a news flag, but no economic-calendar feed was ever wired in, so news windows are not enforced. The execution export for a trade journal, the weekly-activity reminder and the limit-up/down alert were not built either.

## 2. The build and the self test (November 1)

The engine was written the same day, in phases:

- **v0.1.0:** the skeleton. Roster, rule profiles, cards, log, state, and shadow mode on by default.
- **v0.2.0:** `CopyReplication.cs`, with copies, chase, reconciliation and flatten.
- **The self test**, [`CopySelfTest.cs`](../src/AddOns/EvansCopyTrader/CopySelfTest.cs), with the Sim test script [SIM_TESTS.md](SIM_TESTS.md).
- **v0.2.1:** `CopyFirms.cs`. The trader chose per-firm rule tables over per-account overrides.

The self test ran five times that afternoon:

| Run | Passed | Failed | Skipped |
|---|---|---|---|
| 14:12 | 12 | 5 | 2 |
| 14:18 | 14 | 3 | 2 |
| 14:49 | 19 | 1 | 2 |
| 15:20 | 3 | 18 | 0 |
| 15:30 | 21 | 0 | 0 |

The same day turned up the first lifecycle bug. Builds compiled before the supersede guard were still ticking inside NinjaTrader and rewriting the settings every 15 seconds. That bug is the origin of the `AppDomain` token and of the `.v2` file names ([problem](PROBLEMS-AND-SOLUTIONS.md#zombie-engines-old-builds-still-ticking)).

## 3. Live, and the firm rules meeting real accounts (November 2–17)

The test script planned a week in shadow mode on the live accounts first. The record shows the engine copying live from **November 2**, on five Take Profit Trader test accounts, with the trader's own brokerage account as leader.

| Date | Version | What happened, and what changed |
|---|---|---|
| Nov 2 | v0.2.2 | A reconnect replayed a closed round trip into five followers; leader events are now ignored while the connection settles |
| Nov 2–5 | v0.2.3 | "Price feed stale" had fired every few minutes overnight on Nov 2; stale now means no quote at all for 300 s |
| Nov 5 | v0.2.4 | The firm liquidated the test accounts. The engine's drawdown floor was stale (missed day rolls), and its handling of the liquidation cancelled the leader's own exits. Missed rolls are now closed from cash, and a copy cancelled outside the engine drops only that follower |
| Nov 5 | v0.2.5 | **Tradeify Select added**, seeded into the firm table from its help center. Also the "Blown" flag, the "Watch" role (rules enforced, never copied to), no default leader, and the engine count from heartbeats. The monitor window's rebuild began, in three passes modeled on screenshots the trader sent |
| Nov 9 | v0.2.6 | From a check of Tradeify's rules: early-close days with a per-firm flatten time, hedging scope by whole product group, and payout requests that lock the drawdown |
| Nov 9 | v0.2.7–v0.2.9 | "Clear lock" could never clear a drawdown lock. At the buffer the account is now closed and trades micros only, with ES orders converted to MES. The trader then made the buffer a plain stop, with only the firm's own level after it |
| Nov 13 | v0.2.10–v0.2.12 | The pass exit had filled under the goal twice, so exits now budget slippage and commission. Payout goals and cycles were added (winning days, minimums, caps), and Tradeify's funded-account names were recognized |
| Nov 17 | v0.2.13, v0.2.14 | A day with no engine running, so the engine now starts with NinjaTrader. A **Cancel Orders** button cancels every resting order except an open trade's stop and target |

## 4. The trader's own rules (November 17 – December 15)

On 2026-11-17 the trader asked for rules drawn from their own trade history, aimed at the one trade that ends an account. Claude studied the trader's past executions and replayed them in a simulation. The trader approved five rules, which became `CopyRisk.cs` (v0.3.0):

1. a 15-point hard stop that only moves closer;
2. full size only with room (otherwise micros);
3. never add to a losing position;
4. one contract, or two with more room;
5. done for the day after a stop-out.

From then on the file grew rule by rule, each one asked for after a particular trading day. Its header keeps the numbered list.

| Date | Version | What changed |
|---|---|---|
| Nov 18 | v0.3.2 | The first live start of v0.3.0 deadlocked NinjaTrader ([problem](PROBLEMS-AND-SOLUTIONS.md#the-first-live-start-of-v030-froze-ninjatrader)). The fix shipped the same morning |
| Nov 20 → 25 | v0.4.0, v0.4.1 | After a day of repeated losses across accounts, four more rules: a daily loss limit, a start-balance floor once an account is up, one account done = all done, and no unlocking on a bad day (looser settings wait for the next trading day). v0.4.1 added the "freeze protection" (UI reads never wait on the engine) and a warning before a Tradeify payout that could trigger the firm's move to a live account |
| Nov 25 | v0.3.3, v0.4.2 | Only the full stop distance counts as a stop-out. Funded accounts default to the largest payout the rules allow |
| Dec 1 | v0.4.3–v0.4.5 | With accounts at both firms, "all done" became per firm ("each prop firm is independent"). The window's cross-thread crash was fixed, and the state file is never overwritten after a failed read |
| Dec 2–3 | v0.4.6–v0.4.13 | The trader moved to micro contracts. Micros now count as a tenth of a contract, a micro position's stop is set in dollars, and "MES is MES" (a micro stands for ES only when it was sent in place of ES). A follower's own narrower stop ends only its own day, and small (25K) accounts trade micros only |
| Dec 8–9 | v0.4.14, v0.4.15 | At the trader's request, no MES stops, and adds against a trade spaced 10 points apart |
| Dec 10 | v0.4.16–v0.4.18 | After a day when one averaging-down trade ended several evaluations: one MES stop 50 points from the first entry, at most 5 MES, adds 15 points apart, and blocked entry hours. Followers liquidated mid-trade now sit out instead of being bought back in. Messages got a Clear all. The evening session was reopened the same afternoon |
| Dec 15 | v0.4.19 | A 15-minute cool-down after a losing trade, a breakeven exit for an MES position two or more contracts under water, and the stop to breakeven once a trade is 30 points ahead. The next allowed add level is published for the chart |
| Dec 15 (evening) | **v0.5.0** | The trader asked for the rules to be removed at once. One date switch (`RulesOffFrom`) turns rules 1–15 off, along with the drawdown-buffer stop and micros only. What stays: the copier and its sit-out safety, the firm-rule bookkeeping, and two rules of the trader's own: a one-contract trim of an MES position at every 500 dollars of open loss, and a rising floor below the best closed balance |

**Size of the change.** The rollback folders show how much the last day moved. `CopyRisk.cs` was 1,782 lines in the v0.4.18 backup and is 2,596 lines in v0.5.0, the build in this repository. `CopyEngine.cs` and `CopyReplication.cs` changed by 13 and 10 lines.

**How rule changes were handled.** A rule change usually went the same way: the trader described what they wanted, often right after a trading session. Claude restated it as a rule, with its numbers and an example in points and dollars, and laid out the alternatives with their trade-offs. The trader chose, and only then was it built.

The restating step came from experience. A "$750 stop" was once built as a size ratio when the trader meant dollars per trade. On 2026-12-10 the two agreed that a loosening asked for during a trading day takes effect the next day. On 2026-12-15 the trader set that agreement aside to switch the rules off at once; the code records both.

## 5. What carried through

- **The broker is the truth.** From the predecessor to v0.5.0, the engine re-reads positions and orders instead of trusting its memory. Each new kind of event surprise was handled by reconciliation rather than by a special case, from reconnect replays to liquidations to hand trades.
- **One engine.** Most lifecycle bugs were, at root, two copies of the code believing they were in charge: chart instances, zombie builds, a new build reading the file an old one was writing, an install that didn't compile. The add-on, the `AppDomain` token, the heartbeat count and the start-up hook each closed one of those doors.
- **Every version says why.** Each header entry names the day, what was seen, and the change, so the code carries its own history.
- **The trader decides; the engine enforces.** The rules in this repository came from the firms' published rules or from the trader's own requests. The code records which is which.
