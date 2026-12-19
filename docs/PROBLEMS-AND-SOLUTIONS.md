# Problems encountered, and how they were solved

Each entry has three parts: what was seen, the actual cause, and the fix. The version in brackets is where the fix shipped; the same version's note in the file headers under [`src/`](../src) tells the story in the code's own words. All of these happened in live use or in the Sim self test. Account names are replaced with fakes, and amounts from the trader's own accounts are left out.

## Lifecycle and concurrency

### Two copiers after a chart reload (the predecessor)
- **Seen.** In `AccountCycleButton`, every event was printed twice in NinjaTrader's output. "Mirror" orders appeared that the running engine had not created. (2026-10-30)
- **Cause.** Every chart carrying the indicator is an instance, and the instances elected one "engine" through a static field. Two things defeated that:
  - **Recompiles.** A recompile loads a new assembly with its own static field, while charts not yet reloaded keep running the old one.
  - **Chart reloads.** These could skip the dispatcher-based shutdown path, so a terminated instance kept its account event handlers and went on mirroring.
- **Fix.** Inside the indicator [v1.8.1]:
  - account events are unhooked synchronously at termination;
  - a `dead` flag makes a terminated instance ignore every event;
  - engine ownership moved to a 3-second heartbeat;
  - an identical resting copy is adopted instead of a second one being placed [v1.5.1].

  The real fix was taking the copier out of charts altogether ([ARCHITECTURE §1](ARCHITECTURE.md#1-an-add-on-singleton-not-a-chart-indicator)).

### Zombie engines: old builds still ticking
- **Seen.** On the add-on's first day, "Test passed" alarms kept repeating, saved best-day values were blanked, and the shadow-mode setting was rewritten. (2026-11-01)
- **Cause.** NinjaTrader doesn't unload an old compiled assembly until it restarts. Every earlier build's static timer kept ticking and saving its own idea of the settings and state every 15 seconds.
- **Fix.** Two changes, both on 2026-11-01:
  - The newest build writes a token into `AppDomain` data. An engine that sees another token stops its timer and unhooks.
  - The files were renamed `settings.v2.txt` and `state.v2.txt`, so builds from before the guard write to files nothing reads.

### "2 engines running" after every reopen
- **Seen.** The window reported two engines for about 30 seconds every time it was reopened. (2026-11-05)
- **Cause.** The count was parsed from the day's log, which still showed the old build until it had ticked its stop.
- **Fix.** Every build writes a heartbeat (token → last tick) into a dictionary in `AppDomain` data, and the badge counts those that ticked in the last 5 seconds [v0.2.5].

### No engine ran all day
- **Seen.** An evaluation account (`TDFYSL00001` in the code comment) crossed its profit goal with a trade open. It was never closed or locked. (2026-11-17)
- **Cause.** The engine started only when the monitor window or a chart with the cards indicator opened. A workspace change had dropped the window, and NinjaTrader restarted without it.
- **Fix.** The add-on starts the engine from `OnWindowCreated(ControlCenter)`, so it runs from NinjaTrader's start-up. After a compile, NinjaTrader calls the hook again, so the new build starts at once and the old one stops itself [v0.2.13].

### The first live start of v0.3.0 froze NinjaTrader
- **Seen.**
  - Edits saved during the session compiled the add-on four times in 41 seconds, with ES positions open, and the new risk code ran for the first time.
  - The ES chart froze, and the position could not be managed from it.
  - NinjaTrader hung on close, and again on the next start. (2026-11-18)
- **Cause.** A deadlock between two threads:
  - The engine's one-second tick held the engine lock (and the feed lock) while it created a `MarketData` subscription for ES. NinjaTrader's `MarketData` constructor waits for the instrument's thread.
  - The ES chart's render pass, in an indicator that asks the engine before an order goes out, was waiting for the engine lock.
- **Fix.**
  - **v0.3.2, the same morning.** Feeds are created on a pool thread with no lock held, and the dictionary entry is claimed first, so there is one subscription per instrument.
  - **v0.4.1, "freeze protection".**
    - Window and chart reads wait at most 250 ms and fall back to the last answer.
    - Card listeners run after the lock is released.
    - The chart's pre-trade check keeps refusing entries on locked accounts from a lock-free list.
    - The window's scan of open charts gives up after half a second per chart.
  - **A process rule.** NinjaTrader compiles on save, so an edit to a live add-on is a deploy: ask first, and write each change in one save.

### The window crashed when reopened
- **Seen.** Reopening the monitor window threw "Must create DependencySource on same Thread as the DependencyObject". (2026-12-01)
- **Cause.** The window's brushes and styles were static and shared. NinjaTrader can open the next window on a different UI thread, and an unfrozen WPF brush or style bound there throws.
- **Fix.** Every shared brush is frozen, and styles are `[ThreadStatic]`, built once per UI thread [v0.4.4].

### Clicks that waited on the engine
- **Seen.** "Clear all" on the messages and the Blown check box were slow, and sometimes a row didn't leave the grid. (2026-12-10)
- **Cause.**
  - The grid's check-box column commits only when focus moves.
  - The click handler then took the engine lock on the UI thread.
- **Fix.**
  - The check box acts on the click itself.
  - The window hides the card or row at once and tells the engine on a pool thread [v0.4.16].

## Replication

### A reconnect replayed a finished round trip to five followers
- **Seen.** The live connection came back after a three-minute outage. Two of the leader's market orders, already filled and already closed out, arrived as events and were copied to five followers as new market orders. (2026-11-02)
- **Cause.** On reconnect, NinjaTrader re-syncs the account's order book and raises `OrderUpdate` for orders that filled long ago.
- **Fix.** [v0.2.2]
  - Leader order events are ignored while the leader's connection is down, and for `ConnectStableSeconds` (10 s) after it returns.
  - A market order first seen already filled, and older than the transition window, is treated as history.
  - Reconciliation brings the followers in step from positions once the connection has settled.

### Moving an order duplicated its copies (the predecessor)
- **Seen.** Dragging a stop created a second set of copies. (2026-10-30)
- **Cause.** Orders were tracked by object reference, and NinjaTrader hands out a new `Order` object after a change.
- **Fix.** Orders are keyed by `account|OrderId` [v1.4.3]. An entry with no id yet (a market order) is matched by its shape for 5 seconds [v1.4.4]. Both carried into the add-on.

### "Collection was modified" while cancelling copies (the predecessor)
- **Cause.** NinjaTrader raises the cancelled order's event *inside* `Account.Cancel`, on the same thread. The handler changed the list the caller was iterating.
- **Fix.** Loops run over snapshots, and cancels the engine sent itself are remembered (`ourCancels`), so they are never mistaken for the trader's hand cancels [v1.5.2]. Both carried into the add-on.

### The firm's liquidation looked like a hand cancel
- **Seen.** The firm liquidated the Take Profit test accounts, and two things followed. (2026-11-05)
  - The engine cancelled the live leader's own exit orders.
  - Reconciliation then sent `Fix` buys every few seconds to accounts the broker had in liquidation-only mode, and all of them were rejected.
- **Cause.** The liquidation cancelled the followers' copied orders. The engine read that as the trader hand-cancelling a copy, and at the time the rule was "a hand cancel cancels the whole set", leader included.
- **Fix.** [v0.2.4]
  - A copy cancelled outside the engine drops only that follower from the set (`CopySet.Dropped`). The leader and the other copies are untouched.
  - A "liquidation only" rejection, or a rejected `Fix`, locks the account on the first one. Other rejections lock it after three in a row.
  - The trader's rule since then: a blown account is never synced again.

### The engine's drawdown floor sat below the firm's
- **Seen.** On the same day, the firm's own liquidation came before the engine's 200-dollar drawdown buffer had acted. The engine's computed minimum balance was $377 below the firm's. (2026-11-05)
- **Cause.** Loading state wiped the account's trading-day key and day start whenever NinjaTrader restarted on a new day. So a day roll the engine hadn't been running for was never closed, and the end-of-day high it trails from went stale.
- **Fix.** Day keys and starts survive restarts. A missed roll is closed afterwards from the cash balance, and the end-of-day high is never below the day's start [v0.2.4].

### "Clear lock" re-locked the next second
- **Seen.** A Tradeify evaluation reached the drawdown buffer and was locked. Pressing "Clear lock" locked it again within a second. (2026-11-09)
- **Cause.** The room was still under the buffer, so the very next tick hit the same rule. A drawdown lock had no way out.
- **Fix.** At the buffer, the account is closed and then may trade micro contracts only. It returns to full size once it is flat with enough room again [v0.2.7]. The trader then made the buffer a stop with no further stop after it: "once we have hit the $200 stop, switch to micros, there is no stop after that" [v0.2.9].

### The automatic pass exit filled under the goal
- **Seen.** The engine closed an evaluation at its profit goal, twice, and both times the market exit filled just under the goal. The account wasn't passed, the lock released, and trading resumed. (2026-11-13)
- **Cause.** The value was computed from the last trade price plus a flat $2.50 margin. A market exit fills at the bid or ask and pays commission; measured on ES, an exit cost 15.37 per contract (1 tick + 2.87 commission).
- **Fix.** `ExitCost` = every open contract × (2 ticks of slippage + commission). The pass fires only when value − exit cost ≥ goal + margin [v0.2.10]. Payout goals use the same test [v0.2.11].

### MES became ES
- **Seen.** While the leader traded micro S&P (MES), two followers were put into full-size ES by the drift fixer. (2026-12-03)
- **Cause.** On an account allowed only micros, ES orders are converted to MES, and the leader's MES then *stands for* ES so the other followers keep trading ES. The rule decided "stands for ES" from the leader's micros-only flag. A dip in room switched that flag on in the middle of the leader's own MES trade, so its MES position suddenly meant ES.
- **Fix.** The trader's rule: "MES is MES … ES is ES". A micro stands for full size only when it was *sent* in place of full size (a Buy/Sell Market from the ES chart, a converted order, a swapped fill). That is decided when the trade starts, kept until it is over, and saved with the state (`AccountInfo.MicroAsFull`) [v0.4.8].

### One follower's narrower stop ended the day for every account
- **Seen.** Four followers' stops filled, and the "one account done = all done" rule locked every account and closed the leader. The leader's own stop was far away. (2026-12-03)
- **Cause.** A follower with less room had a narrower stop, and any account's stop-out counted as the day's end for the firm.
- **Fix.** Only a stop-out on an account the trader trades by hand (the leader, or a watched account) ends the day for the firm. A follower stopped by its own narrower stop is done alone [v0.4.9, v0.4.11].

### The fixer bought liquidated followers back in
- **Seen.** After the firm liquidated followers mid-trade, reconciliation kept buying them back into the leader's position. (2026-12-10)
- **Cause.** To reconciliation, a flat follower while the leader is long is simply drift.
- **Fix.** The engine remembers which side each follower held in the leader's current trade. A follower that held it and is now flat while the leader is still in has been closed by its own stop, the firm or the trader. It **sits out** the rest of that trade, its leftover orders are cancelled, and it joins the next trade [v0.4.17].

### Locked after a stop the trader had moved closer
- **Seen.** The trader tightened their stop, it filled, and the account was locked for the day as a stop-out. (2026-11-25)
- **Fix.** Only a fill at the full hard-stop distance, at the stop's own rounded price or worse, is a stop-out. A stop the trader moved closer is an ordinary loss. The trader put it as "15 points total" [v0.3.3, refined in v0.4.7].

### A dismissed warning came straight back
- **Seen.** "No way to acknowledge or get rid of all messages." (2026-12-10)
- **Cause.** Most warnings are re-raised every tick while their condition holds, so a dismissed one returned as a new card a second later.
- **Fix.** A dismissed condition stays quiet until it gets more severe, has been gone for 10 minutes, or a new trading day starts. Events (each one new) always show [v0.4.16].

## Roster

### A leader nobody chose
- **Seen.** With the brokerage connection down, a Tradeify evaluation became the leader. (2026-11-05)
- **Cause.** With no saved leader on the roster, the engine defaulted to the first connected account.
- **Fix.** The leader is never chosen by default. With none set, a sticky card asks, and the window keeps the saved leader in its list even while it is offline [v0.2.5].

### A hand trade on an excluded account went unseen
- **Seen.** A trade on an account marked "excluded" wasn't noticed by anything. (2026-11-05)
- **Fix.** The excluded role was removed. Every connected account is a leader, a follower, or "watch": its rules are checked and enforced, but it is never copied to [v0.2.5].

## Deployment and persistence

### A new build erased the state file
- **Seen.** After an install, the engine started with empty state: winning days, best days and the day's locks were gone. (2026-12-01)
- **Cause.** The new build read `state.v2.txt` while the old build was replacing it. The read failed ("being used by another process"), the new build started from nothing, and its next save wrote nothing over the file.
- **Fix.** [v0.4.5]
  - Reads share the file and retry for about 3 seconds.
  - A file that exists but couldn't be read is never written over; a critical card asks for a restart.
  - A one-time `state.repair.txt` is merged at start and then renamed. That day's values were rebuilt from the engine's own logs.

### An install that never compiled
- **Seen.** After an install, the previous build kept running. Its old "one done = all done" rule, which was still global, locked the five Take Profit accounts because of a Tradeify account's daily loss line. (2026-12-01)
- **Cause.** The files had been copied in while NinjaTrader was closed, and NinjaTrader doesn't compile copied files at start-up.
- **Fix.** v0.4.4 lifted locks that another firm's account had set. Installs since then happen only while NinjaTrader runs, and each is confirmed by the log's `engine start v…` line.

### A failed compile looks like nothing happened
- **Seen.** After an install, the old build kept running and no error was visible. (2026-12-02)
- **Cause.** A method's signature had changed and three callers in another file were missed. NinjaTrader keeps the old DLL when a compile fails and shows the errors only in the NinjaScript Editor.
- **Fix.** The trader exported the editor's error list, which made the cause clear. Since then, a signature change is checked against every file in the add-on before it is installed.

## Testing

### What the Sim feed can't show
- **Constraint.** Two scenarios in the spec can't be produced on Sim accounts:
  - **The chase** needs a fill on the leader that a follower misses, and the Sim feed fills everyone alike.
  - **A connection drop:** the Sim connection forgets its working orders on reconnect, while a live broker keeps them.
- **What was done.** Both scenarios are reported as skipped or manual by the self test. They were watched in live use, and the reconnect behavior did turn up a real bug on the first live day (above).

### A self-test run with 18 failures
- **Seen.** In the fourth self-test run on 2026-11-01, the followers received no copies, and 18 of 21 scenarios failed. Ten minutes later the fifth run passed 21 of 21.
- **What is known.** In the report, the failing scenarios time out with the leader holding its position or orders and both followers flat, with no orders. The cause isn't recorded in the surviving notes, so it isn't guessed at here.
