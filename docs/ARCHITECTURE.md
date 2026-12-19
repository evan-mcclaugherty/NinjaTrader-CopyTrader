# Architecture

EvansCopyTrader is one NinjaTrader 8 **add-on** (a class derived from `AddOnBase`) plus a thin chart indicator. The engine is a single static class split across four files. Everything else, the monitor window, the chart cards and the self test, is a client of it.

```
 NinjaTrader 8 process
 ════════════════════════════════════════════════════════════════════════════════════
  Control Center opens ──▶ EvansCopyTraderAddOn.OnWindowCreated ──▶ CopyEngine.AddRef()

  NinjaTrader account threads             System.Threading.Timer, every 1 s
  OrderUpdate / PositionUpdate            Tick(): roster, rules, risk, reconcile
            │                               │
            └───────────────┬───────────────┘
                            ▼
  ┌──────────────────── lock (sync) ─────────────────────┐
  │ CopyEngine  (one static partial class, four files)   │
  │   CopyReplication.cs  copies, chase, reconcile,      │
  │                       flatten, micro conversion      │
  │   CopyEngine.cs       roster, firm rules, locks,     │
  │                       cards, log, state              │
  │   CopyFirms.cs        rule rows per firm             │
  │   CopyRisk.cs         the trader's own rules         │
  └───────┬───────────────────┬──────────────────────────┘
          │                   │ Send(): Account.CreateOrder(..., OrderEntry.Manual, ...)
          │                   ▼
          │             Tradovate, through NinjaTrader's connection
          │
          │ Updated / CardRaised events (raised after the lock is released)
          ▼
  Monitor window (WPF)                   EvansCopyTraderCards (on each chart)
  both read Snapshot() / Cards(): TryEnter 250 ms, else the last answer

  Documents\NinjaTrader 8\EvansCopyTrader\
    settings.v2.txt  state.v2.txt  firms.txt  ui.txt   key=value; written to .tmp, then File.Replace
    log\YYYY-MM-DD.txt   selftest\YYYY-MM-DD HHmm.txt
```

The sections below are the decisions that shape the code. Each gives the decision, what else was possible, why this way, and what it cost. Line excerpts are from [`src/`](../src) as published.

---

## 1. An add-on singleton, not a chart indicator

**Decision.** The engine lives in an `AddOnBase`, as one static class per NinjaTrader process. It starts when the Control Center window is created, so it runs from NinjaTrader's start-up whether or not any window or chart is open.

```csharp
// EvansCopyTrader.cs
protected override void OnWindowCreated(Window window)
{
    ControlCenter cc = window as ControlCenter;
    if (cc == null)
        return;
    // v0.2.13: the engine starts with NinjaTrader (the Control Center is the first window), so the rules run whether
    // or not the monitor window is open or in the workspace. After a compile NinjaTrader calls this again for the
    // open Control Center, so the new build starts at once and the old one stops itself.
    if (!engineRef)
    {
        engineRef = true;
        try { CopyEngine.AddRef("NinjaTrader"); }
        catch (Exception ex) { NinjaTrader.Code.Output.Process("EvansCopyTrader: the engine did not start: " + ex, PrintTo.OutputTab1); }
    }
```

**Alternatives.**
- **The predecessor's approach** ([`AccountCycleButton.cs`](../src/Indicators/AccountCycleButton.cs)): every chart carrying the indicator is an instance, and the instances elect one "engine" through a static field and a 3-second heartbeat.
- **A strategy** (NinjaTrader's `Strategy` class). It would be tied to one chart and one instrument, which doesn't fit a process-wide copier.

**Why.** The per-chart design kept producing two copiers:
- A chart reload could skip the indicator's dispatcher shutdown path, so a dead instance kept mirroring.
- After a recompile, instances built on the old assembly kept their own copy of the static `engine` field.
- The diagnosis in the predecessor's notes was "event lines printed twice = a stale instance on another chart". The spec ([SPEC.md §2](SPEC.md)) names the add-on as the fix: it "removes the stale-instance and two-engines problems".

**Cost.** One add-on is still compiled into a new assembly at every recompile, so "one engine" needed a second mechanism (§2). Starting from the window or a chart wasn't enough either: on 2026-11-17 a workspace change dropped the window, NinjaTrader restarted without it, and no engine ran that day. v0.2.13 moved the start to the Control Center hook shown above.

## 2. One engine per process, across recompiles

**Decision.** Each compiled build of the engine writes a random token into `AppDomain` data, which is shared by every assembly in the process. The newest build's token wins. A build that sees a token other than its own stops its timer, unhooks every account and says so in the log.

```csharp
// CopyEngine.cs, Tick()
if (superseded) return;
object current = AppDomain.CurrentDomain.GetData(TokenSlot);
if (current != null && !myToken.Equals(current))
{
    superseded = true;
    Heartbeat(false);
    try { if (timer != null) { timer.Dispose(); timer = null; } } catch { }
    try { UnhookAll(); } catch { }
    Log("engine build " + myToken.Substring(0, 6) + " stopped: a newer build is running. Close and reopen the window.");
```

The window's "N engines running" badge counts live heartbeats: a `Dictionary<string, DateTime>` of build token to last tick, stored in the same `AppDomain` slot. Before that, the count came from parsing the day's log, and it showed "2" for 30 seconds after every reopen.

**Why.** NinjaTrader never unloads an old assembly before a restart. Its static timer keeps ticking, and its static state keeps saving. On 2026-11-01, builds from before this guard kept running all day, repeating "Test passed" alarms and overwriting settings ([problem](PROBLEMS-AND-SOLUTIONS.md#zombie-engines-old-builds-still-ticking)).

**Consequences.**
- The settings and state files were renamed `settings.v2.txt` and `state.v2.txt`, so pre-guard builds still running would write to files nobody reads.
- `CopyEngine.IsRunning` (started, not superseded, first pass done) lets chart code fail closed. An order pre-check on a chart still tied to an old build refuses entries instead of guessing.

## 3. One lock serializes the engine, and nothing under it waits on a NinjaTrader UI thread

**Decision.** The spec planned a queue drained by one worker. The build uses a single lock (`sync`). NinjaTrader raises account events on its own threads, and each handler takes the lock. The one-second timer takes the same lock with a short `TryEnter` and skips a beat if the engine is busy. Engine state is changed only under the lock, one thing at a time. The few values the UI reads without it are `volatile` or replaced whole, never edited in place: the leader's name, the pause flag, the list of locked accounts, the early-close days.

```csharp
// CopyReplication.cs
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
```

Each account, rule pass and reconcile runs in its own `try`/`catch`, so one failure never stops the loop. The spec required this ("every order operation is wrapped so one failure never stops the loop").

**Why a lock and not a queue.** Every event handler needs the current snapshot of positions and orders, and so does every timer pass. A lock gives the same serial guarantee without a second copy of the state. The handlers are short: they decide and submit, and the broker's answer arrives as another event.

**The cost, and the rules it produced.** A lock is only safe if nothing under it waits on another thread that might be waiting on the lock. On 2026-11-18 that happened ([problem](PROBLEMS-AND-SOLUTIONS.md#the-first-live-start-of-v030-froze-ninjatrader)). Three rules came out of it:

1. **Never create NinjaTrader objects that wait on an instrument or UI thread while holding the lock.** The engine's own price feed is created on a pool thread with no lock held:

   ```csharp
   // CopyReplication.cs, EnsurePrices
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
   ```

2. **UI threads never wait long.** The window and the chart indicators read the engine several times a second on their own threads. They wait at most `UiWaitMs` (250 ms) and otherwise use the last answer:

   ```csharp
   public static List<AccountInfo> Snapshot()
   {
       if (!Monitor.TryEnter(sync, UiWaitMs)) return lastSnapshot;
       try { lastSnapshot = infos.Values.OrderBy(a => a.Name).ToList(); return lastSnapshot; }
       finally { Monitor.Exit(sync); }
   }
   ```

   A chart's pre-trade check (`RiskCheck`) that can't get the lock within 500 ms still refuses to open anything on an account found in the last tick's lock-free list of locked accounts.

3. **Listeners run after the lock is released.** Card events (sounds, chart redraws) fire outside the lock. Slow clicks, such as acknowledging many cards or ticking an account as blown, hand their work to a pool thread, so the window hides the row at once and never waits.

## 4. The broker is the truth: reconciliation, not event replay

**Decision.** Copying events as they arrive is the fast path. Correctness comes from **reconciliation**: every `ReconcileSeconds` (3 s), and on "Sync now", each follower's positions are compared, instrument by instrument, with what the leader holds. The difference is fixed at market with orders named `Fix`. Working orders are then compared and matched.

A difference is acted on only when it is not in flight:
- The leader acted within `TransitionSeconds` (5 s).
- The engine itself just sent something.
- A market order is still working.

The fix is two orders, never one that crosses through zero:

```csharp
// CopyReplication.cs, ReconcilePositions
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
```

A fix that doesn't take is retried after `FixRetrySeconds` (5 s), up to `FixRetries` (3). After that the account shows as drifting with a sticky card, and the engine keeps checking every 30 s.

**Why.** Events lie in both directions:
- On a reconnect, NinjaTrader re-syncs the account's order book and fires events for orders that filled long ago.
- A broker can drop an order without a fill.
- A trader can hand-trade a follower.

The spec's principle (§10a) is "the engine never trusts its memory of events". Every copy is named `Copy <leader order id>`, so after a restart the copies can be re-linked to the leader's orders with no history at all. An identical copy already resting is adopted, never duplicated. The same reconcile pass that catches a missed entry also brings everything back in step after a crash or a reconnect.

**Exceptions that came from live use.**
- **Sit out.** A follower whose position was closed while the leader stayed in (its own stop, or the firm's liquidation) is not bought back in. It sits out the rest of that trade (v0.4.17).
- **No replayed fills.** Leader events are ignored while the leader's connection is down or settling (`ConnectStableSeconds`, 10 s), because the re-sync replays old fills (v0.2.2).

## 5. Linked sets and echo memory: moves that converge

**Decision.** A leader order and its copies form a **set** with one agreed price and size. Moving any member, the leader or any copy, moves the rest. Hand-cancelling a copy drops only that follower from the set. The spec said it would cancel the whole set; v0.2.4 changed that after a firm's liquidation cancelled the copies and the engine took it as a hand cancel ([problem](PROBLEMS-AND-SOLUTIONS.md#the-firms-liquidation-looked-like-a-hand-cancel)).

Two details make this converge instead of ping-ponging:

- **Orders are keyed by `account|OrderId`, not by object.** NinjaTrader hands out a new `Order` object after a change. Keying by reference duplicated copies on every move (found in the predecessor, v1.4.3).
- **The engine remembers its own changes.** Each change it sends goes into `pendingChange`. When the order's next event still shows the old values, that is the engine's own echo, not the trader moving the order.

```csharp
// CopyReplication.cs, LeaderOrderEvent (accepted / working: a changed value means the trader or the ATM moved it)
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
```

An order against the leader's position is an **exit**. It goes only to followers that hold a position, capped at their size, and is queued for followers still waiting on their entry. When the leader goes flat, followers still holding the instrument are closed at market after `FlatDelaySeconds` (2 s), and their copied exits are cancelled.

## 6. Never send blind

**Decision.** Where the engine can't be sure of an account's state, it doesn't send.

**The chase.** When one member of a set fills and others haven't after `ChaseSeconds` (3 s), the unfilled ones are cancelled. A market order for the unfilled remainder goes out **only when the cancel is confirmed**. No confirmation within 10 s raises a critical card, and nothing is sent. The trader asked for exactly this, cancel first, to avoid a double entry.

```csharp
// CopyReplication.cs, ChaseTick
foreach (string k in chaseWaiting.Where(kv => (now - kv.Value).TotalSeconds > 10).Select(kv => kv.Key).ToList())
{
    chaseWaiting.Remove(k);
    Log("chase: no cancel confirmation for " + k + " after 10 s; NOT sending a market order");
    RaiseCard(CardSeverity.Critical, k.Split('|')[0], "Chase not confirmed", "The cancel of a copy was never confirmed. Nothing was sent blind. Check the account by hand.", true, "chase-" + k);
}
```

**Stale prices.** When the price feed is down, or no quote has arrived for `StaleSeconds`, the drawdown rule pauses with a card rather than acting on old numbers.

**A rejected account.** A "liquidation only" rejection locks the account on the first one. Other rejections lock it after three in a row, so a dead account is never hammered every few seconds.

## 7. One door for every order

**Decision.** Every order the engine creates goes through one function, `Send()`: copies, fixes, chases, the leader-flat closes and the hard stops. The exceptions are whole-instrument closes (flatten time, locks, backstops). Those use NinjaTrader's own `Account.Flatten`, which also cancels the instrument's working orders.

```csharp
// CopyReplication.cs
private static Order Send(AccountInfo tgt, Instrument instr, OrderAction action, OrderType type, int qty, double limit, double stop, string oco, string name, TimeInForce tif, DateTime gtd, string logLine)
{
    if (ShadowOnce("send-" + tgt.Name + "-" + name + "-" + instr.FullName + "-" + action, logLine)) return null;
    Order o = tgt.Account.CreateOrder(instr, action, type, OrderEntry.Manual, tif, qty, limit, stop, oco, name, gtd, null);
    tgt.Account.Submit(new[] { o });
    tgt.LastEngineOrder = DateTime.Now;
    Log(tgt.Name + " <- " + logLine);
    return o;
}
```

**Why.** Three properties then hold everywhere at once:
- **Shadow mode.** `ShadowOnce` logs `SHADOW would …` once and returns.
- **The manual flag.** Every order is `OrderEntry.Manual`, a prop-firm requirement the trader set when first asking for a copier (the predecessor's v1.8.2).
- **One log line per order.** OCO groups are re-created per account (`oco + "_" + account`), so one account's bracket can't cancel another's.

**Before a copy reaches `Send()`.** Two guards refuse it with a card, leaving the leader untouched:

- **The direction lock.** No copy may leave two accounts on opposite sides of one product family (ES with MES). For a firm whose hedging rule covers a whole product group (`HedgeByGroup`: ES, NQ, YM and RTY as one group, volatility products counting the other way), an opposite position anywhere in the group is refused too.
- **The contract cap.** A copy that would take a follower past its rule row's cap is refused.

## 8. Rules act before the line, and locks survive restarts

**Decision.** Every tick, each account is evaluated against its rule row.

**What is evaluated.**
- **Trailing drawdown, three models.** End-of-day trailing (Test), intraday trailing including open profit (PRO), and end-of-day trailing from a zero start (PRO+). Each stops trailing at the start balance, or at start + `DrawdownLockAbove` for Tradeify funded accounts.
- **The profit target**, with the firm's consistency rule raising it when one day is too large a share of the profit.
- **A daily cap** under the target.
- **The daily close and early-close days**, per firm.
- **Payout goals.**

**Locks.** Hitting a rule closes the account at market, cancels its orders and locks it. A locked account stays flat whoever trades it: anything found on it is closed again, at most every 30 s. Locks are written to the state file at once.

**The pass rule** is an example of acting before the line. The exit is a market order, so it fills at the bid or ask and pays commission. The pass fires only when the value *after* the exit would still clear the goal:

```csharp
// CopyEngine.cs, Evaluate
// v0.2.10: only when the value after paying for the exit (slippage + commission on every open contract) still
// clears the goal, so the market exit cannot land under it.
if (ai.EffectiveTarget > 0 && !ai.LockedPassed && ai.Value - ai.ExitCost >= start + ai.EffectiveTarget + PassDollars)
{
    ai.LockedPassed = true; ai.LockReason = "passed";
```

Before v0.2.10 the margin was a flat $2.50. Twice the automatic exit filled just under the goal, the account wasn't passed, and the lock released ([problem](PROBLEMS-AND-SOLUTIONS.md#the-automatic-pass-exit-filled-under-the-goal)).

**Firms are data.**
- Take Profit Trader's numbers are built in (`RuleProfile.For`).
- Every other firm is a `FirmDef` in `firms.txt` ([CopyFirms.cs](../src/AddOns/EvansCopyTrader/CopyFirms.cs)): a name, the account-name prefixes that identify it, and rule rows (type × size) with the same fields. Tradeify Select is seeded once and is then editable like any other firm.
- A plain brokerage account is a firm with no rows: copied, never locked.
- An account from an unknown firm raises a card: *Set up firm / Brokerage / Later*.

**Per firm, not global.** "One account done for the day locks the others" applies only within one firm (v0.4.3; the trader: "each prop firm is independent").

## 9. The self-test harness drives Sim accounts through the real API

**Decision.** There is no mock of NinjaTrader. [`CopySelfTest.cs`](../src/AddOns/EvansCopyTrader/CopySelfTest.cs) runs inside NinjaTrader on a background thread. It places orders on a Sim leader (`Sim101`) through the same `Account` API that a Chart Trader click uses, then waits, with timeouts, for what the spec requires on two Sim followers (`Sim201`, `Sim301`).

**Preconditions.** It refuses to start unless test mode is on (roster = Sim accounts only), shadow mode is off, and all three Sim accounts are connected.

```csharp
// CopySelfTest.cs, scenario 17: the double-exit check
Scenario(17, "leader stop fills: everyone flat, nobody short", () =>
{
    Submit(leader, OrderAction.Buy, OrderType.Market, 1, 0, 0, "Entry");
    if (!Wait(() => Pos(f1) == 1 && Pos(f2) == 1, 10, "followers long 1")) return false;
    double stop = Tick(-8);
    Submit(leader, OrderAction.Sell, OrderType.StopMarket, 1, 0, stop, "Stop1");
    if (!Wait(() => CopyStops(f1).Count == 1 && CopyStops(f2).Count == 1, 10, "Copy stops resting")) return false;
    if (!AskMarket("DOWN", Tick(-12), "so the stop at " + stop + " fills on every account", () => Pos(leader) == 0, 180)) return false;
    // the followers' copied stops fill too, or the Flat order closes them; either way nobody may end short
    DateTime until = DateTime.Now.AddSeconds(12);
    while (DateTime.Now < until) { if (Pos(f1) < 0 || Pos(f2) < 0) return Fail("a follower went SHORT after the stop fill (double exit)"); Thread.Sleep(250); }
```

**Scenarios that need the market to move.** Stop fills, resting-limit fills, the daily cap and the drawdown buffer can't be triggered by the harness alone. It raises a card ("Push ES DEC26 DOWN past …") and waits up to four minutes while the trader drives NinjaTrader's Simulated Data Feed there.

**Coverage.** There are 22 scenarios in the published harness:
- entry, stop, moves in both directions, cancel, a resting limit, leader close;
- a hand trade and a hand order on a follower;
- pause and resume, sync, flatten all, a reversal, a refused leader change, the flatten time;
- stop, limit and stop-entry fills, the commission check, a firm set up by hand;
- the daily cap and the drawdown buffer.

**Runs on 2026-11-01**, from the `selftest\` reports (ES on the Simulated Data Feed):

| Run | Passed | Failed | Skipped | Note |
|---|---|---|---|---|
| 14:12 | 12 | 5 | 2 | failures in the leader change, flatten time, stop fill, daily cap and drawdown scenarios |
| 14:18 | 14 | 3 | 2 | stop fill, daily cap, drawdown |
| 14:49 | 19 | 1 | 2 | the drawdown scenario timed out waiting for the market push |
| 15:20 | 3 | 18 | 0 | the followers received no copies; the cause isn't recorded |
| 15:30 | **21** | **0** | **0** | scenarios 1–14, 16–21 and 23 |

**Speed.** In the passing run, the copy scenarios (entry, stop, moves, cancel) passed in 0.3 s each, measured with the harness's 250 ms polling.

**What the harness can't test.** Two cases are left to live use, as the file header says:
- **The chase.** It needs a fill that the followers miss, which the Sim feed never produces.
- **The connection drop.** The Sim connection forgets its orders on reconnect, while a live broker keeps them.

**Shadow mode** (`ShadowMode`, on by default in a fresh install) is the other half of testing. Every decision runs and is logged as `SHADOW would …`, and nothing is sent.

## 10. Persistence: plain text, atomic writes, and never overwrite what couldn't be read

**Decision.** Settings, state and firms are `key=value` text files. Each file is written whole to a `.tmp` file and swapped in with `File.Replace`:

```csharp
// CopyEngine.cs, WriteKv
string tmp = path + ".tmp";
File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
```

Reads share the file (`FileShare.ReadWrite | FileShare.Delete`) and retry for about 3 seconds. A file that exists but can't be read is **never written over** for the rest of the session. A critical card asks the trader to restart instead.

**Why.** On 2026-12-01 a new build started while the old one was replacing the state file. The read failed ("being used by another process"), the new build started with empty state, and it saved that over the trader's history ([problem](PROBLEMS-AND-SOLUTIONS.md#a-new-build-erased-the-state-file)). The same release added a one-time `state.repair.txt`: if present at start, its values win, and it is renamed `state.repair.applied-<time>.txt` so it applies once.

**What is persisted.** Per account: the trading-day key and day start, the end-of-day high and peak, the best day, every lock and its reason, payout cycle bookkeeping, and the micro and sit-out flags. The shape, with invented values:

```
# EvansCopyTrader state 2026-12-01 16:05:00
TDFYSL00001.dayKey=2026-12-02
TDFYSL00001.dayStart=50000
TDFYSL00001.eodHigh=50000
TDFYSL00001.lockedPassed=0
TDFYSL00001.lockedCapDay=
TDFYSL00001.lockReason=
TDFYSL00001.sitOut=0
```

What is **not** persisted is replication state. Sets, pending exits and chases are rebuilt from the broker's snapshot and the copies' names (§4).

**The trading day.** It rolls at `DayRollHour` (16:00 Mountain = 6 PM ET, the futures session open). A roll the engine wasn't running for is closed afterwards, from the cash balance (v0.2.4).

## 11. The trader's own rules: a separate file, and a switch

**Decision.** Rules that are the trader's own, rather than the firm's, live in [`CopyRisk.cs`](../src/AddOns/EvansCopyTrader/CopyRisk.cs), numbered 1 to 15. Its header records each rule, the day it was asked for, and the reason.

**Where the rules hook in.** Every order event passes `RiskOrderEvent` before replication sees it, and every tick runs `RiskTick` per account.

**The hard stop (rule 1)** shows the style. Every position gets a resting stop-market order named `HardStop`. It is a native order held at the broker, so it works even if NinjaTrader hangs. It only ever moves closer: dragged further away, it is put back; cancelled, it comes back. If the price is past it and the trade is still open after `BackstopSeconds`, the engine closes the position at market.

```csharp
// CopyRisk.cs: dragged closer by the trader: that is the stop now, and it never goes back out
if (hs != null && hs.OrderState != OrderState.PartFilled && hs.StopPrice > 0 && (side > 0 ? hs.StopPrice > want + tick / 2 : hs.StopPrice < want - tick / 2))
{
    want = hs.StopPrice;
    st.Sent = hs.StopPrice;		// v0.4.19: the engine's own price now (rule 15 tightening it is not "dragged further away")
}
st.Tightest = want;
```

**Rule 9** ("no way out on a bad day"): a looser risk setting asked for during a trading day takes effect the next trading day, while a tighter one applies at once. Shadow and test mode, which switch the rules off, can't be turned on while an account is done for the day.

**v0.5.0.** On the evening of 2026-12-15 the trader asked for the rules to be removed at once. Rather than deleting the rules' code, one date switch turns them off. The self test already ran with the rules off (`RiskOn` is false while it runs):

```csharp
public static readonly DateTime RulesOffFrom = new DateTime(2026, 12, 15, 19, 0, 0);
public static bool RulesOff { get { return DateTime.Now >= RulesOffFrom; } }
private static bool RiskOn { get { return !CopySelfTest.Running && !RulesOff; } }
```

**What stays on with the rules off:**
- the copier and its safety (a liquidated follower sits out);
- the firm-rule bookkeeping (target, consistency cap, payouts);
- two rules of the trader's own: an MES position 500 dollars down in open loss closes one contract (again at every further 500), and a rising floor below the best closed balance.

## 12. The window and the chart cards are clients

**Decision.** The monitor window ([EvansCopyTrader.cs](../src/AddOns/EvansCopyTrader/EvansCopyTrader.cs)) and [`EvansCopyTraderCards`](../src/Indicators/EvansCopyTraderCards.cs) compute nothing. They read snapshots, send button presses, and redraw on the engine's `Updated` event, which they marshal to their own dispatcher.

**WPF and threads.** NinjaTrader can open windows on different UI threads. Shared static brushes bound on a second thread threw "Must create DependencySource on same Thread as the DependencyObject" (2026-12-01). Since v0.4.4, every shared brush is frozen, and styles are `[ThreadStatic]`, one per UI thread.

**Cards.** One card per condition key, so a flapping condition reuses its card.
- **Severities.** Info clears itself, warning clears or is dismissed, and critical cards are usually sticky until acknowledged.
- **Lingering.** A cleared card stays visible for `CardLingerSeconds`.
- **Dismissed warnings.** A dismissed warning stays quiet while its condition keeps recurring, until it gets more severe, 10 minutes pass, or a new trading day starts (v0.4.16).
- **Sounds.** The chart indicator plays one sound per card across all charts.

---

## Repository map

| Path | What |
|---|---|
| `src/AddOns/EvansCopyTrader/CopyEngine.cs` | Types (`AccountInfo`, `RuleProfile`, `Card`), lifecycle and the build token, roster, `Evaluate` (firm rules, locks, payouts), cards, log, persistence |
| `src/AddOns/EvansCopyTrader/CopyReplication.cs` | Account hooks, copy sets, `Send`, direction lock and hedging scope, chase, reconciliation, flatten, micro conversion, the engine's price feeds |
| `src/AddOns/EvansCopyTrader/CopyRisk.cs` | The trader's rules 1–15, the chart pre-check `RiskCheck`, the hard stop, the v0.5.0 switch and the two kept rules |
| `src/AddOns/EvansCopyTrader/CopyFirms.cs` | `FirmRule`, `FirmDef`, firm load and save, the Tradeify seed, unknown-firm handling |
| `src/AddOns/EvansCopyTrader/CopySelfTest.cs` | The Sim self test |
| `src/AddOns/EvansCopyTrader/EvansCopyTrader.cs` | `AddOnBase` entry point, monitor window and grid, settings and firm forms |
| `src/Indicators/EvansCopyTraderCards.cs` | Chart client for cards |
| `src/Indicators/AccountCycleButton.cs` | The predecessor (see [HISTORY.md](HISTORY.md)) |
