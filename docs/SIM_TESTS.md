# EvansCopyTrader: Sim test script (phase 3 and 4)

> **Published as written on 2026-11-01**, the script the trader followed in NinjaTrader. "Me" in it is the AI
> assistant that wrote the engine. The self test it describes is [`CopySelfTest.cs`](../src/AddOns/EvansCopyTrader/CopySelfTest.cs);
> the results of its runs are in [ARCHITECTURE.md §9](ARCHITECTURE.md#9-the-self-test-harness-drives-sim-accounts-through-the-real-api).

Run on the Simulated Data Feed or on live data with Sim accounts. Nothing here touches a live
account: test mode makes the roster Sim accounts only.

## Setup, once

1. Control Center > Accounts: make sure Sim101, Sim201 and Sim301 exist (right-click > Add
   simulation account for the missing ones). Give each 25,000 so the numbers look familiar.
2. AccountCycleButton: turn its mirror off on every chart while testing, so two copiers are
   not fighting over the Sim accounts.
3. Compile (F5). Open New > EvansCopyTrader. Settings: tick **Test mode**, leave **Shadow mode**
   ticked, Save. The badge reads SHADOW MODE (test mode, Sim accounts) and the grid shows the
   three Sim accounts. Set the leader to Sim101.
4. A chart with Chart Trader set to Sim101, MES.

## Pass 1: shadow on Sim (nothing is sent, read the log)

Trade on Sim101 and watch the log for "SHADOW would ..." lines:

- Market buy 1: a "would send Copy" line per follower.
- Limit sell above with a stop below (or an ATM): "would send Copy" for each, then "would move"
  when you drag one.
- Cancel the limit: "would cancel".
- Close the position: "would send Flat" for each follower two seconds after Sim101 is flat.

If a line is missing, stop and tell me what you did and what the log said.

## Pass 2: live on Sim, automatically

Settings: untick Shadow mode, keep Test mode ticked, Save. Press **Self test**, confirm the
instrument (front month, MES 12-26), Run. The harness drives Sim101 through the account API and
watches Sim201 and Sim301. The log shows one PASS / FAIL / SKIP line per scenario and a card
sums it up at the end; the full transcript is in `EvansCopyTrader\selftest\`. It takes about
five minutes. Press Self test again to abort. Scenario 7 is the resting limit (copy, move, cancel); 20 and 21 are market-driven fills of a resting limit and a stop entry (push DOWN, then UP). The chase and the connection drop are not tested on Sim: the Sim feed forgets its orders on reconnect, and it never produces a fill one account misses. Both get watched during the shadow week on live.
Flatten time (16) needs chart time before 15:57.

Three scenarios need the market to move, and the harness asks you with a card on the chart:
stop fill (17, push DOWN), daily cap (18, push UP) and drawdown buffer (19, push DOWN). The
cap and drawdown scenarios use the second instrument and size you give when starting the test
(default ES 12-26 x3, 150 dollars a point per account: the cap is about 5 points away, the
drawdown about 9). If the Sim rejects 3 ES for margin, use x2 or x1. Scenario 23 checks that a
round trip costs commission (the Sim accounts have a commission template applied). Scenario 24
creates a firm by hand (prefix Sim, one rule row), checks the Sim accounts pick up its numbers,
then deletes it and checks they go back to Take Profit. The card names the direction and the price to pass;
drive the Simulated Data Feed there and the scenario continues on its own. In test mode the Sim
accounts play Take Profit Test accounts (size from the cash, 25,000 = 25K), which is what makes
the rules testable. Each run of 19 costs the Sim accounts about 1,300; once a balance falls
under 22,500 the size guess fails and the rule scenarios refuse to run, so reset the three Sim
accounts to 25,000 now and then (Control Center > Accounts > right-click > Reset).

## Pass 2 by hand, if you want to watch each step

Settings: untick Shadow mode, keep Test mode ticked, Save. Badge reads TEST MODE: copying
live on Sim accounts. Rows go to Copying.

| # | Do this on Sim101 | Expect on Sim201 and Sim301 |
| --- | --- | --- |
| 1 | Market buy 1 MES | Long 1 within a second, order named Copy |
| 2 | Place a stop 10 ticks below | Same stop on both, named Copy <id> |
| 3 | Drag the stop | Both stops follow |
| 4 | Drag the copy's stop on Sim201 by hand | Sim101 and Sim301 follow it (the set keeps one price) |
| 5 | Cancel the stop on Sim101 | Both copies cancelled |
| 6 | Close the position (Chart Trader Close) | Both flat about two seconds later, order named Flat |
| 7 | Limit buy 1 below the market, wait for a fill | Copies rest at the same price; when Sim101 fills, any copy not filled within 3 s is cancelled and sent to market (Chase) |
| 8 | While flat, hand-buy 1 MES on Sim201 | Within about 8 s Sim201 is sold back to flat, order named Fix, card "Fixed 201" |
| 9 | Long 1 on Sim101, then hand-place a stop on Sim301 | Within about 8 s the stop is cancelled, card "Hand order undone 301" |
| 10 | Long 1 on Sim101, press Pause, close Sim101 | Followers stay long. Press Resume: both are closed by Fix within seconds |
| 11 | Long 1 on Sim101, press Sync now | Nothing happens (already in step), log says sync requested |
| 12 | Long 1 on Sim101, press Flatten all, answer Yes | All three flat, all orders gone, card "Flatten all" |
| 13 | Sell 2 while long 1 on Sim101 (a reversal) | Followers are sold 1 to flat by the copy, then sold 1 more by Fix after the transition window. Never opposite the leader |
| 14 | Change the leader to Sim201 while Sim101 is long | Refused with a card. Flatten, then it works |
| 15 | Disconnect the Sim connection with positions open, reconnect | No cards for the drop. After about 10 s of stable connection the engine compares and logs "in step" or sends a Fix |
| 16 | Set flatten time to two minutes from now, hold a position | At that minute everything is flattened, card "Flatten time", no entries copied until 16:00 |

## Pass 3: shadow on live for a week

Settings: tick Shadow mode, untick Test mode, Save. The roster is the TPT accounts again and
nothing is sent. Trade as usual with AccountCycleButton doing the copying. Each evening read
`Documents\NinjaTrader 8\EvansCopyTrader\log\<date>.txt` and compare the "SHADOW would" lines
with what AccountCycleButton actually did. When a week passes with no surprises, the switch to
live is the same checkbox.
