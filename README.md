# NinjaTrader Copy Trader (EvansCopyTrader)

**A NinjaTrader 8 add-on that copies one leader account's trading to every other connected prop-firm account, keeps each account inside its firm's rules, and repairs any account that stops following.** It runs once per NinjaTrader process, from start-up, whether or not a window or chart is open.

![The copy trader's monitor window: copying on, one leader and four followers on Tradeify Select 25K evaluations, each row with its value, profit from the start, the liquidation level, room above it, distance to the profit target, the consistency rule and its state; the footer shows the engine's rules](docs/images/monitor.png)
<sub>The monitor window after the close. Account numbers and balances are made up for this screenshot; the layout, rules and states are the program's own.</sub>

It was built between 2026-10-30 and 2026-12-15 for one futures trader's own evaluation and funded accounts at Take Profit Trader and Tradeify, both connected through Tradovate. It began as a feature inside a chart indicator. When that design started running two copiers at once, it was rebuilt as a process-wide add-on, and then hardened through six weeks of live use. That history is the most instructive part; start with **[docs/HISTORY.md](docs/HISTORY.md)**.

> **A display project.** This repository shows the design, the code and how they evolved. The code is NinjaScript and compiles inside NinjaTrader 8, but it is not a product. It isn't packaged or supported, and it is **not financial advice**. It is not affiliated with or endorsed by NinjaTrader, Tradovate, Take Profit Trader or Tradeify. Copying trades between prop-firm accounts is governed by each firm's own rules, which change; anyone copying trades has to check them with the firm first. Account names, balances and the trader's own trade history are left out (see [What is not included](#what-is-not-included)).

| | |
|---|---|
| Add-on (C#, NinjaScript) | 9,937 lines in 6 files, 1,289 of them comment lines (each version's change and its reason are recorded in the file headers) |
| Chart indicators (C#) | a 346-line chart client for the add-on's alerts; `MicroTradeFlags` (1,224 lines), which checks Chart Trader's buttons against the engine's risk rules; the 1,791-line predecessor, `AccountCycleButton` |
| Design documents | the original [spec](docs/SPEC.md), which lists 36 required failure behaviors, and the [Sim test script](docs/SIM_TESTS.md) |
| Self test | 22 scenarios, driven through NinjaTrader's account API on three Sim accounts. Five runs on 2026-11-01; the last passed 21 of 21 (scenario 24 was added later) |
| Versions | spec on 2026-11-01, live on 2026-11-02, v0.5.0 on 2026-12-15 |

---

## What it does

- **One leader, every other account follows.** Entries, exits, stops and targets (OCO brackets re-created per account), price and size moves, and cancels are copied at the same size and on the same instrument. Every order the engine sends is flagged as a manual order.
- **Followers are kept in step, not just sent copies.** Every few seconds each follower's positions and working orders are compared with the leader's, and any difference that is not in flight is fixed at market. A fix that doesn't take escalates to a sticky alert.
- **Firm rules are enforced before the firm enforces them.** Profit targets, three trailing-drawdown models, a daily consistency cap, contract caps, the daily close, early-close days, and counter positions across accounts (hedging) are all handled. An account is closed and locked a margin before the line, not at it.
- **Restarts and connection drops are routine.** State is on disk, copies are named after the leader's order id, and after any interruption the engine re-reads the broker's view and resumes. It sends something only if the accounts really differ.
- **Cards, not pop-ups.** Info, warning and critical alerts are listed under the monitor window's Messages button. A small indicator also shows them on the charts the trader is watching, with a sound.
- **Payout tracking** per funded account: the balance a payout needs, winning days in the cycle, and what the payout would pay out.
- **The trader's own discipline rules** (v0.3.0–v0.4.19): a hard stop that only moves closer, size by room, no adding to a loser, a cool-down after a loss, and more. The trader asked for each one. In v0.5.0 the trader asked for them all to be switched off, keeping only two simpler ones. The code is kept, behind a single date switch.
- **Shadow, test and self-test modes.** In shadow mode nothing is sent (the log says what *would* be). In test mode the roster is Sim accounts only. The self test drives a Sim leader and checks the followers.

## How it works

```
 NinjaTrader 8 (one process)
 ───────────────────────────────────────────────────────────────────────────────────────
  Account events on NinjaTrader's threads            System.Threading.Timer, every 1 s
  OrderUpdate · PositionUpdate                       Tick(): roster, rules, risk, reconcile
          │                                                   │
          └──────────────────── lock (sync) ──────────────────┘   one engine lock: all engine
                                     │                            work runs one thing at a time
   CopyEngine  (one static partial class; the newest compiled build wins, older ones stop)
     CopyReplication.cs   leader events → copies, chase, reconcile → "Fix", leader flat → "Flat"
     CopyEngine.cs        roster, firm rules and locks, cards, log, state on disk
     CopyFirms.cs         per-firm rule tables (Take Profit Trader built in, Tradeify seeded)
     CopyRisk.cs          the trader's own rules (hard stop, size, cool-down, ...)
                                     │  orders: Send() → Account.CreateOrder(..., OrderEntry.Manual, ...)
                                     ▼
                       Tradovate, through NinjaTrader's connection

  UI threads never wait on the engine for long (TryEnter 250 ms, else the last answer):
     Monitor window: Control Center > New > EvansCopyTrader        Chart: EvansCopyTraderCards
  Disk (Documents\NinjaTrader 8\EvansCopyTrader\): settings.v2.txt, state.v2.txt, firms.txt, log\, selftest\
```

The decisions that carry the design (details, alternatives and code in **[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)**):

1. **An add-on singleton, not a chart indicator.** One engine per NinjaTrader process, started with the Control Center. A token in `AppDomain` data makes older compiled builds stop, so no chart reload or recompile leaves two copiers running.
2. **One lock, and no call under it that waits on a NinjaTrader UI or instrument thread.** NinjaTrader's event threads and the timer are serialized by one lock. Windows and charts never wait on it for long.
3. **The broker is the truth.** Reconciliation compares snapshots, not remembered events, so the same pass is correct after a crash, a reconnect or a restart.
4. **Idempotent replication.** Orders are keyed by account and order id. Copies are named after the leader's order, and an identical copy that is already resting is adopted rather than duplicated. The engine remembers which changes it sent itself, so their echoes are never mistaken for the trader's moves.
5. **Never send blind.** A chase cancels the stragglers first and sends a market order only once each cancel is confirmed. A fix closes the wrong side and opens the right side as two orders.
6. **Rules act before the line.** Locks are written to disk at once and survive restarts.

## Versions

| Generation | Shape | What ended it |
|---|---|---|
| `AccountCycleButton` mirror (v1.3–v1.8.2, 2026-10-30) | a chart indicator; its instances elect one "engine" through a static field and a 3-second heartbeat | after a recompile or chart reload, stale instances kept copying; it had no drift repair |
| EvansCopyTrader v0.1–v0.2.14 (Nov 1–17) | add-on singleton: replication, reconciliation, firm rules, cards, self test | it grew; the next generation is the same engine |
| v0.3.0–v0.4.19 (Nov 17 – Dec 15) | + the trader's own risk rules (`CopyRisk.cs`), each one asked for after a trading day | the trader asked for them to be removed |
| **v0.5.0** (Dec 15) | copier, firm rules, and two rules of the trader's own | (this copy) |

→ **[docs/HISTORY.md](docs/HISTORY.md)**

## Problems worth reading about

- **The first live start of a new version froze NinjaTrader.** The engine's timer held its lock while it created a price feed, and a chart's render pass was waiting on that same lock. → [details](docs/PROBLEMS-AND-SOLUTIONS.md#the-first-live-start-of-v030-froze-ninjatrader)
- **A reconnect copied a finished round trip to five followers.** → [details](docs/PROBLEMS-AND-SOLUTIONS.md#a-reconnect-replayed-a-finished-round-trip-to-five-followers)
- **A new build read the state file mid-save and wrote an empty one over it.** → [details](docs/PROBLEMS-AND-SOLUTIONS.md#a-new-build-erased-the-state-file)
- **Old builds kept trading after a recompile.** → [details](docs/PROBLEMS-AND-SOLUTIONS.md#zombie-engines-old-builds-still-ticking)
- **The firm's liquidation looked like the trader cancelling,** and the engine cancelled the leader's exits. → [details](docs/PROBLEMS-AND-SOLUTIONS.md#the-firms-liquidation-looked-like-a-hand-cancel)

→ **[docs/PROBLEMS-AND-SOLUTIONS.md](docs/PROBLEMS-AND-SOLUTIONS.md)**

## Repository layout

```
src/AddOns/EvansCopyTrader/
  CopyEngine.cs         roster, rule engine, locks, cards, log, persistence, lifecycle (one static partial class...)
  CopyReplication.cs    ...the half that talks to the broker: copies, chase, reconciliation, flatten, micro conversion
  CopyRisk.cs           the trader's own risk rules 1-15 and the two kept in v0.5.0
  CopyFirms.cs          firm definitions: rule rows per account type and size, name prefixes, hedging scope
  CopySelfTest.cs       the self-test harness (Sim101 leader, Sim201 / Sim301 followers)
  EvansCopyTrader.cs    the AddOn entry point, the monitor window, settings and firm forms (WPF)
src/Indicators/
  EvansCopyTraderCards.cs   chart client: the engine's cards on a chart, with sounds
  MicroTradeFlags.cs        Chart Trader's buttons checked against the engine's risk rules; micro positions and the next add level
  AccountCycleButton.cs     the predecessor: account button + hotkey, eval-goal monitor, per-chart mirror
docs/
  ARCHITECTURE.md, PROBLEMS-AND-SOLUTIONS.md, HISTORY.md
  SPEC.md, SIM_TESTS.md     the original design and test script (2026-11-01)
```

## Testing

NinjaScript has no unit-test runner of its own. The engine was tested in three ways:

- **The self test** ([CopySelfTest.cs](src/AddOns/EvansCopyTrader/CopySelfTest.cs)) runs inside NinjaTrader against three Sim accounts. It places orders on the Sim leader through the same `Account` API that Chart Trader uses, so the engine can't tell the difference, and waits with timeouts for what the spec requires on the followers. Scenarios that need the market to move ask the trader, through a card, to push the Simulated Data Feed up or down.
- **Shadow mode** runs every code path but sends nothing, and logs `SHADOW would ...` instead.
- **Live use**, with each version's change recorded in the file headers next to the incident that caused it.

None of this can run outside NinjaTrader 8 with Sim accounts set up.

## How it was built

This is a personal tool, built for real trading by its only user. Development was AI-assisted:

- **The trader** set the goals ("bullet proof", one leader, no size ratios). They made every trading and risk decision, usually by choosing between options with the trade-offs laid out. They signed off the spec, ran the self tests (moving the simulated market when the harness asked), compiled the add-on in NinjaTrader, used it live, and reported problems with screenshots and the engine's log.
- **[Claude Code](https://claude.com/claude-code)** wrote the implementation: the spec draft, all of the C# in this repository, the Sim test script, the studies of the trader's own trade history behind the risk rules, the version notes in the file headers, and these documents. Separate read-only review agents checked the larger versions for compile errors and misfires before they were installed.

What made that work:

- **A spec first**, with a table of failure cases and the required behavior for each, signed off before any code.
- **Version notes that name the incident.** Each header entry says what happened, when, and what changed.
- **Shadow mode and a self test**, so new order paths ran on Sim accounts or dry before they ran live.
- **Treating a save as a deploy.** NinjaTrader usually compiles NinjaScript as soon as a file under `bin\Custom` is saved, even with live positions open. So changes were prepared in a scratch folder and copied in at once, with the trader's go-ahead. Each install was confirmed by the engine's `engine start v…` line in its log.

## What is not included

- **Account data.** Account names and numbers, balances, P&L, payouts, and the settings, state and log files are all left out. Account ids in comments are replaced with fakes of the same shape (`TDFYSL00001`, `FTDFYSLX00002`).
- **The trader's trade history** and the studies built on it. The dollar results and fills that some version notes quoted are removed from the comments; the rules they led to are described as written.
- **Firm help-center text.** The firms' rules are restated in the project's own words. The current rules are on the firms' own help centers ([Take Profit Trader](https://takeprofittraderhelp.zendesk.com/hc/en-us), [Tradeify](https://help.tradeify.co)).
- **NinjaTrader itself, and market data.**

## Related repositories

- **[NinjaTrader-Indicators](https://github.com/evan-mcclaugherty/NinjaTrader-Indicators)**: the chart indicators used alongside the copier, including the volume-weighted regression bands.
- **[PriceActionBarReader](https://github.com/evan-mcclaugherty/PriceActionBarReader)**: a price-action bar-reading indicator and a Python backtester.

## License

Copyright © 2026 Evan McClaugherty. All rights reserved; published for viewing only. See [LICENSE](LICENSE).
