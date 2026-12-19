// EvansCopyTrader v0.2.0 (2026-11-01) — self test on Sim accounts
//
// Runs the Sim scenarios from AI Project\EvansCopyTrader\SIM_TESTS.md by itself. It drives the
// leader (Sim101) through the same Account API a mouse click in Chart Trader uses, so the engine
// cannot tell the difference, then watches the followers (Sim201, Sim301) and waits, with a
// timeout, for what the spec says should happen. Each scenario logs PASS or FAIL with the time it
// took, and the whole run is written to Documents\NinjaTrader 8\EvansCopyTrader\selftest\.
//
// Preconditions, checked before anything is sent: test mode on, shadow mode off, the three Sim
// accounts connected (Simulated Data Feed or any connection), the instrument known. It refuses to
// run otherwise. Nothing here can reach a live account: test mode makes the roster Sim only.
//
// Not covered here: the chase (needs a fill the followers miss, which the Sim feed never produces)
// and the connection drop (the Sim feed forgets its orders on reconnect, so it cannot be tested
// there; live, the broker keeps them, and the shadow week shows the reconnect behavior).

#region Using declarations
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NinjaTrader.Cbi;
using NinjaTrader.Data;
#endregion

namespace NinjaTrader.NinjaScript.AddOns
{
	public static class CopySelfTest
	{
		public static bool Running { get { return running; } }
		private static volatile bool running;
		private static volatile bool abort;
		private static Account leader, f1, f2;
		private static Instrument instr, big;		// small instrument for the mechanics, big one (with size) for the rule scenarios
		private static int bigQty = 1;
		private static MarketData md, mdBig;
		private static double lastPrice, lastBig;
		private static readonly StringBuilder report = new StringBuilder();
		private static int passed, failed, skipped;
		private static readonly TimeSpan Parked = new TimeSpan(23, 59, 0);

		public static void Abort() { abort = true; }

		/// <summary>Start the run on a background thread. Returns a reason when it cannot start.</summary>
		/// <summary>bigSpec = "ES 12-26 x3": the instrument and size for the cap and drawdown scenarios, so the dollars move in a few points.</summary>
		public static string Start(string instrumentName, string bigSpec)
		{
			if (running) return "A self test is already running.";
			if (!CopyEngine.TestMode) return "Turn Test mode on first (Settings). The self test only runs against Sim accounts.";
			if (CopyEngine.ShadowMode) return "Turn Shadow mode off first (Settings), with Test mode on. In shadow mode nothing would be sent.";
			leader = Find("Sim101"); f1 = Find("Sim201"); f2 = Find("Sim301");
			if (leader == null || f1 == null || f2 == null) return "Sim101, Sim201 and Sim301 must all exist and be connected (Control Center > Accounts).";
			instr = Instrument.GetInstrument((instrumentName ?? "").Trim());
			if (instr == null) return "Instrument '" + instrumentName + "' is not known. Use the front month, for example MES 12-26.";
			string bs = (bigSpec ?? "").Trim();
			int x = bs.LastIndexOf('x');
			bigQty = 1;
			if (x > 0 && int.TryParse(bs.Substring(x + 1).Trim(), out bigQty)) bs = bs.Substring(0, x).Trim(); else bigQty = 1;
			big = bs.Length == 0 ? instr : Instrument.GetInstrument(bs);
			if (big == null) return "Big-move instrument '" + bs + "' is not known. Example: ES 12-26 x3.";
			if (bigQty < 1) bigQty = 1;
			abort = false; running = true;
			passed = failed = skipped = 0;
			report.Length = 0;
			new Thread(Run) { IsBackground = true, Name = "EvansCopyTrader self test" }.Start();
			return null;
		}

		private static Account Find(string name)
		{
			lock (Account.All)
				return Account.All.FirstOrDefault(a => a.Name == name && a.Connection != null && a.Connection.Status == ConnectionStatus.Connected);
		}

		// ================================================================ the run
		private static void Run()
		{
			TimeSpan savedFlatten = CopyEngine.FlattenTime;
			try
			{
				Say("SELF TEST start on " + instr.FullName + " (leader Sim101, followers Sim201 / Sim301)");
				md = new MarketData(instr);
				md.Update += OnMarketData;
				if (!Wait(() => lastPrice > 0, 15)) { Say("no market data for " + instr.FullName + " after 15 s; is the Simulated Data Feed connected?"); return; }
				if (big.FullName != instr.FullName)
				{
					mdBig = new MarketData(big);
					mdBig.Update += OnMarketDataBig;
					if (!Wait(() => lastBig > 0, 15)) { Say("no market data for " + big.FullName + " after 15 s"); return; }
				}
				else lastBig = lastPrice;
				Say("big-move scenarios use " + big.FullName + " x" + bigQty + " (" + (bigQty * big.MasterInstrument.PointValue).ToString("N0") + " dollars a point per account)");
				CopyEngine.SetLeader("Sim101");
				if (CopyEngine.IsPaused) CopyEngine.Resume();
				// the engine copies no entries after the flatten time; park it out of the way for the run (restored at the end)
				CopyEngine.UpdateSettings(CopyEngine.DrawdownBuffer, CopyEngine.WarnDollars, Parked, CopyEngine.AccountFilter);
				Say("flatten time parked at 23:59 for the run (was " + savedFlatten.ToString(@"hh\:mm") + ")");
				Reset("start");

				Scenario(1, "market entry is copied", () =>
				{
					Submit(leader, OrderAction.Buy, OrderType.Market, 1, 0, 0, "Entry");
					return Wait(() => Pos(f1) == 1 && Pos(f2) == 1, 10, "followers long 1");
				});

				Scenario(2, "stop is copied", () =>
				{
					Submit(leader, OrderAction.Sell, OrderType.StopMarket, 1, 0, Tick(-10), "Stop1");
					return Wait(() => CopyStops(f1).Count == 1 && CopyStops(f2).Count == 1, 10, "a Copy stop on each follower");
				});

				Scenario(3, "moving the leader's stop moves the copies", () =>
				{
					Order lo = Working(leader).FirstOrDefault(o => o.OrderType == OrderType.StopMarket);
					if (lo == null) return Fail("leader has no stop");
					double px = Tick(-20);
					Change(lo, 0, px, lo.Quantity);
					return Wait(() => CopyStops(f1).Any(o => Near(o.StopPrice, px)) && CopyStops(f2).Any(o => Near(o.StopPrice, px)), 10, "both copies at " + px);
				});

				Scenario(4, "moving a copy by hand moves the leader and the other copy", () =>
				{
					Order c = CopyStops(f1).FirstOrDefault();
					if (c == null) return Fail("Sim201 has no Copy stop");
					double px = Tick(-30);
					Change(c, 0, px, c.Quantity);
					return Wait(() => Working(leader).Any(o => o.OrderType == OrderType.StopMarket && Near(o.StopPrice, px)) && CopyStops(f2).Any(o => Near(o.StopPrice, px)), 10, "leader and Sim301 at " + px);
				});

				Scenario(5, "cancelling the leader's stop cancels the copies", () =>
				{
					List<Order> stops = Working(leader).Where(o => o.OrderType == OrderType.StopMarket).ToList();
					if (stops.Count == 0) return Fail("leader has no stop");
					leader.Cancel(stops);
					return Wait(() => CopyStops(f1).Count == 0 && CopyStops(f2).Count == 0, 10, "no Copy stops left");
				});

				Scenario(7, "resting limit: copied, moved, cancelled", () =>
				{
					double px = Tick(-20);
					Submit(leader, OrderAction.Buy, OrderType.Limit, 1, px, 0, "Limit1");
					if (!Wait(() => CopyLimits(f1).Any(o => Near(o.LimitPrice, px)) && CopyLimits(f2).Any(o => Near(o.LimitPrice, px)), 10, "a Copy limit at " + px + " on each follower")) return false;
					Order lo = Working(leader).FirstOrDefault(o => o.OrderType == OrderType.Limit);
					if (lo == null) return Fail("leader has no limit");
					double px2 = Tick(-24);
					Change(lo, px2, 0, 2);
					if (!Wait(() => CopyLimits(f1).Any(o => Near(o.LimitPrice, px2) && o.Quantity == 2) && CopyLimits(f2).Any(o => Near(o.LimitPrice, px2) && o.Quantity == 2), 10, "both copies at " + px2 + " size 2")) return false;
					leader.Cancel(Working(leader).Where(o => o.OrderType == OrderType.Limit).ToList());
					return Wait(() => CopyLimits(f1).Count == 0 && CopyLimits(f2).Count == 0, 10, "no Copy limits left");
				});

				Scenario(6, "leader close closes the followers", () =>
				{
					Submit(leader, OrderAction.Sell, OrderType.Market, 1, 0, 0, "Close");
					return Wait(() => Pos(leader) == 0, 10, "leader flat") && Wait(() => Pos(f1) == 0 && Pos(f2) == 0, 10, "followers flat (Flat order)");
				});

				Reset("before 8");
				Scenario(8, "a hand trade on a follower is undone", () =>
				{
					Submit(f1, OrderAction.Buy, OrderType.Market, 1, 0, 0, "Hand");
					if (!Wait(() => Pos(f1) == 1, 10, "Sim201 long 1 by hand")) return false;
					return Wait(() => Pos(f1) == 0, 25, "Sim201 back to flat (Fix)");
				});

				Reset("before 9");
				Scenario(9, "a hand order on a follower is cancelled", () =>
				{
					Submit(leader, OrderAction.Buy, OrderType.Market, 1, 0, 0, "Entry");
					if (!Wait(() => Pos(f2) == 1, 10, "Sim301 long 1")) return false;
					Submit(f2, OrderAction.Sell, OrderType.StopMarket, 1, 0, Tick(-15), "HandStop");
					if (!Wait(() => Working(f2).Any(o => o.Name == "HandStop"), 10, "hand stop resting on Sim301")) return false;
					return Wait(() => !Working(f2).Any(o => o.Name == "HandStop"), 25, "hand stop cancelled by reconciliation");
				});

				Reset("before 10");
				Scenario(10, "pause leaves followers alone, resume fixes them", () =>
				{
					Submit(leader, OrderAction.Buy, OrderType.Market, 1, 0, 0, "Entry");
					if (!Wait(() => Pos(f1) == 1 && Pos(f2) == 1, 10, "followers long 1")) return false;
					CopyEngine.Pause();
					Submit(leader, OrderAction.Sell, OrderType.Market, 1, 0, 0, "Close");
					if (!Wait(() => Pos(leader) == 0, 10, "leader flat")) return false;
					Thread.Sleep(8000);
					if (Pos(f1) != 1 || Pos(f2) != 1) return Fail("followers were touched while paused");
					CopyEngine.Resume();
					return Wait(() => Pos(f1) == 0 && Pos(f2) == 0, 25, "followers flat after Resume");
				});

				Reset("before 11");
				Scenario(11, "sync now with everything in step sends nothing", () =>
				{
					Submit(leader, OrderAction.Buy, OrderType.Market, 1, 0, 0, "Entry");
					if (!Wait(() => Pos(f1) == 1 && Pos(f2) == 1, 10, "followers long 1")) return false;
					int before = OrderCount(f1) + OrderCount(f2);
					CopyEngine.SyncNow();
					Thread.Sleep(6000);
					int after = OrderCount(f1) + OrderCount(f2);
					return after == before ? true : Fail("sync sent " + (after - before) + " order(s) although nothing differed");
				});

				Scenario(12, "flatten all", () =>
				{
					Submit(leader, OrderAction.Sell, OrderType.StopMarket, 1, 0, Tick(-10), "Stop1");
					if (!Wait(() => CopyStops(f1).Count == 1, 10, "a Copy stop on Sim201")) return false;
					CopyEngine.FlattenAll("self test");
					return Wait(() => Pos(leader) == 0 && Pos(f1) == 0 && Pos(f2) == 0 && Working(leader).Count == 0 && Working(f1).Count == 0 && Working(f2).Count == 0, 15, "all flat, no orders");
				});

				Reset("before 13");
				Scenario(13, "leader reversal: followers end on the leader's side, never opposite", () =>
				{
					Submit(leader, OrderAction.Buy, OrderType.Market, 1, 0, 0, "Entry");
					if (!Wait(() => Pos(f1) == 1 && Pos(f2) == 1, 10, "followers long 1")) return false;
					Thread.Sleep(6000);		// let the transition window pass so the reversal is a clean event
					Submit(leader, OrderAction.Sell, OrderType.Market, 2, 0, 0, "Reverse");
					if (!Wait(() => Pos(leader) == -1, 10, "leader short 1")) return false;
					bool ok = Wait(() => Pos(f1) == -1 && Pos(f2) == -1, 30, "followers short 1");
					return ok;
				});

				Reset("before 14");
				Scenario(14, "leader change is refused while a position is open", () =>
				{
					Submit(leader, OrderAction.Buy, OrderType.Market, 1, 0, 0, "Entry");
					if (!Wait(() => Pos(f1) == 1, 10, "Sim201 long 1")) return false;
					CopyEngine.SetLeader("Sim201");
					Thread.Sleep(1500);
					bool refused = CopyEngine.LeaderName == "Sim101";
					if (!refused) Say("    leader changed to " + CopyEngine.LeaderName + " with positions open; the reset puts it back");
					return refused;
				});

				Reset("before 16");
				if (DateTime.Now.Hour >= CopyEngine.DayRollHour || DateTime.Now.TimeOfDay > new TimeSpan(15, 57, 0))
				{
					Skip(16, "flatten time", "needs chart time before 15:57 (the flatten window closes at the 16:00 day roll)");
				}
				else
				{
					Scenario(16, "flatten time closes everything", () =>
					{
						Submit(leader, OrderAction.Buy, OrderType.Market, 1, 0, 0, "Entry");
						if (!Wait(() => Pos(f1) == 1 && Pos(f2) == 1, 10, "followers long 1")) return false;
						CopyEngine.ResetFlattenDay();
						TimeSpan t = DateTime.Now.TimeOfDay.Add(TimeSpan.FromSeconds(3));
						CopyEngine.UpdateSettings(CopyEngine.DrawdownBuffer, CopyEngine.WarnDollars, t, CopyEngine.AccountFilter);
						bool ok = Wait(() => Pos(leader) == 0 && Pos(f1) == 0 && Pos(f2) == 0, 20, "everything flat at flatten time");
						if (!ok) return false;
						// entries are not copied after the close
						Submit(leader, OrderAction.Buy, OrderType.Market, 1, 0, 0, "LateEntry");
						Thread.Sleep(5000);
						bool stayedFlat = Pos(f1) == 0 && Pos(f2) == 0;
						Submit(leader, OrderAction.Sell, OrderType.Market, 1, 0, 0, "LateClose");
						Wait(() => Pos(leader) == 0, 10, "leader flat");
						CopyEngine.UpdateSettings(CopyEngine.DrawdownBuffer, CopyEngine.WarnDollars, Parked, CopyEngine.AccountFilter);
						Say("    flatten time parked again at 23:59");
						return stayedFlat ? true : Fail("an entry was copied after the flatten time");
					});
				}

				// ---- scenarios that need the market to move: the trader drives the Simulated Data Feed ----
				Reset("before 17");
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
					return Pos(f1) == 0 && Pos(f2) == 0 && Working(f1).Count == 0 && Working(f2).Count == 0 ? true : Fail("followers not clean after the stop fill: " + State());
				});

				Reset("before 20");
				Scenario(20, "resting limit entry fills on everyone when the market comes down to it", () =>
				{
					double px = Tick(-6);
					Submit(leader, OrderAction.Buy, OrderType.Limit, 1, px, 0, "Limit1");
					if (!Wait(() => CopyLimits(f1).Count == 1 && CopyLimits(f2).Count == 1, 10, "Copy limits resting")) return false;
					if (!AskMarket("DOWN", Tick(-10), "so the buy limit at " + px + " fills on every account", () => Pos(leader) == 1, 180)) return false;
					if (!Wait(() => Pos(f1) == 1 && Pos(f2) == 1, 15, "followers long 1 from their own limit or the chase")) return false;
					Thread.Sleep(8000);
					return Pos(f1) == 1 && Pos(f2) == 1 && Working(f1).Count == 0 && Working(f2).Count == 0 ? true : Fail("followers not exactly long 1 with nothing working: " + State());
				});

				Reset("before 21");
				Scenario(21, "stop entry fills on everyone when the market comes up to it", () =>
				{
					double px = Tick(+6);
					Submit(leader, OrderAction.Buy, OrderType.StopMarket, 1, 0, px, "StopEntry");
					if (!Wait(() => CopyStops(f1).Count == 1 && CopyStops(f2).Count == 1, 10, "Copy stop entries resting")) return false;
					if (!AskMarket("UP", Tick(+10), "so the buy stop at " + px + " fills on every account", () => Pos(leader) == 1, 180)) return false;
					if (!Wait(() => Pos(f1) == 1 && Pos(f2) == 1, 15, "followers long 1")) return false;
					Thread.Sleep(8000);
					return Pos(f1) == 1 && Pos(f2) == 1 && Working(f1).Count == 0 && Working(f2).Count == 0 ? true : Fail("followers not exactly long 1 with nothing working: " + State());
				});

				Reset("before 23");
				Scenario(23, "commission shows in the balance after a round trip", () =>
				{
					double cash0 = leader.Get(AccountItem.CashValue, Currency.UsDollar);
					double real0 = leader.Get(AccountItem.RealizedProfitLoss, Currency.UsDollar);
					Submit(leader, OrderAction.Buy, OrderType.Market, 1, 0, 0, "Entry");
					if (!Wait(() => Pos(f1) == 1 && Pos(f2) == 1, 10, "followers long 1")) return false;
					Submit(leader, OrderAction.Sell, OrderType.Market, 1, 0, 0, "Close");
					if (!Wait(() => Pos(leader) == 0 && Pos(f1) == 0 && Pos(f2) == 0, 15, "all flat")) return false;
					Thread.Sleep(3000);
					double cash1 = leader.Get(AccountItem.CashValue, Currency.UsDollar);
					double real1 = leader.Get(AccountItem.RealizedProfitLoss, Currency.UsDollar);
					double commission = (real1 - real0) - (cash1 - cash0);		// what the cash lost beyond the trade's own P&L
					Say("    Sim101 round trip: realized " + (real1 - real0).ToString("N2") + ", cash " + (cash1 - cash0).ToString("N2") + ", commission " + commission.ToString("N2"));
					if (commission <= 0) return Fail("no commission seen in the cash (Sim account commission template not applied?)");
					return true;
				});

				Reset("before 24");
				Scenario(24, "a firm set up by hand: its rules apply to matching accounts and go away when deleted", () =>
				{
					foreach (Account a in new[] { leader, f1, f2 }) CopyEngine.TestResetDay(a.Name);
					double cash = Math.Floor(leader.Get(AccountItem.CashValue, Currency.UsDollar) / 1000) * 1000;
					var def = new FirmDef { Name = "SelfTestFirm", Prefixes = "Sim" };
					def.Rules.Add(new FirmRule { Type = "Eval", SizeLabel = "25K", StartBalance = cash, ProfitTarget = 1000, MaxDrawdown = 800, ConsistencyPct = 0.30, MaxMinis = 2 });
					CopyEngine.SaveFirm(def);
					Thread.Sleep(2500);
					bool ok = true;
					try
					{
						AccountInfo a = CopyEngine.Snapshot().FirstOrDefault(x => x.Name == "Sim101");
						if (a == null || a.Firm != Firm.Custom || a.RuleKey != "Eval 25K" || a.Rules == null) return Fail("Sim101 not matched to the firm: firm " + (a == null ? "?" : CopyEngine.FirmName(a)) + ", rules '" + (a == null ? "" : a.RuleKey) + "'");
						Say("    Sim101 under " + CopyEngine.FirmName(a) + " " + a.RuleKey + ": daily cap " + a.DailyCap.ToString("N0") + ", drawdown " + a.Rules.MaxDrawdown.ToString("N0") + ", cap " + a.Rules.MaxMinis + " minis");
						if (Math.Abs(a.DailyCap - 300) > 1) ok = Fail("daily cap should be 300 (30% of 1,000), is " + a.DailyCap.ToString("N0"));
						if (Math.Abs(a.Rules.MaxDrawdown - 800) > 1) ok = Fail("drawdown should be 800");
					}
					finally
					{
						CopyEngine.DeleteFirm(def.Id);
						Thread.Sleep(2500);
					}
					AccountInfo back = CopyEngine.Snapshot().FirstOrDefault(x => x.Name == "Sim101");
					if (back == null || back.Firm != Firm.TakeProfitTrader) return Fail("Sim101 did not return to Take Profit rules after the firm was deleted");
					Say("    back to " + CopyEngine.FirmName(back) + " " + CopyEngine.RuleLabel(back) + ", daily cap " + back.DailyCap.ToString("N0"));
					return ok;
				});

				double perPoint = bigQty * big.MasterInstrument.PointValue;
				Reset("before 18");
				Scenario(18, "daily cap: all three lock and flatten at the day's cap", () =>
				{
					foreach (Account a in new[] { leader, f1, f2 }) CopyEngine.TestResetDay(a.Name);
					Thread.Sleep(2500);
					if (!AllRuled()) return Fail("Sim accounts have no rule set (size not guessed from cash; reset the Sim accounts to 25,000)");
					double cap = CopyEngine.Snapshot().Where(a => a.Name == "Sim101").Select(a => a.DailyCap).FirstOrDefault();
					Submit(leader, big, OrderAction.Buy, OrderType.Market, bigQty, 0, 0, "Entry");
					if (!Wait(() => Pos(f1, big) == bigQty && Pos(f2, big) == bigQty, 15, "followers long " + bigQty + " " + big.FullName + " (Sim margin? lower the size)")) return false;
					double pts = Math.Ceiling(cap / perPoint) + 1;
					double target = big.MasterInstrument.RoundToTickSize(lastBig + pts);
					if (!AskMarket(big, "UP", target, "about " + pts + " points, so each account's day P&L passes the " + cap.ToString("N0") + " daily cap", () => Locked("cap") == 3, 240)) return false;
					return Wait(() => Pos(leader, big) == 0 && Pos(f1, big) == 0 && Pos(f2, big) == 0, 15, "all flat after the cap lock");
				});

				Reset("before 19");
				Scenario(19, "drawdown buffer: all three stopped out and micros only 200 above the minimum balance", () =>
				{
					foreach (Account a in new[] { leader, f1, f2 }) CopyEngine.TestResetDay(a.Name);
					Thread.Sleep(2500);
					if (!AllRuled()) return Fail("Sim accounts have no rule set (size not guessed from cash; reset the Sim accounts to 25,000)");
					Submit(leader, big, OrderAction.Buy, OrderType.Market, bigQty, 0, 0, "Entry");
					if (!Wait(() => Pos(f1, big) == bigQty && Pos(f2, big) == bigQty, 15, "followers long " + bigQty + " " + big.FullName + " (Sim margin? lower the size)")) return false;
					double room = CopyEngine.Snapshot().Where(a => a.Name == "Sim101").Select(a => a.DrawdownRoom).FirstOrDefault();
					double pts = Math.Ceiling(Math.Max(0, room - CopyEngine.DrawdownBuffer) / perPoint) + 1;
					double target = big.MasterInstrument.RoundToTickSize(lastBig - pts);
					if (!AskMarket(big, "DOWN", target, "about " + pts + " points, so each account reaches the drawdown buffer", () => MicroOnlyCount() == 3, 240)) return false;
					bool ok = Wait(() => Pos(leader, big) == 0 && Pos(f1, big) == 0 && Pos(f2, big) == 0, 15, "all flat after the buffer stop (micros only from then on)");
					foreach (Account a in new[] { leader, f1, f2 }) CopyEngine.TestResetDay(a.Name);		// leave the accounts usable
					return ok;
				});

			}
			catch (Exception ex) { Say("self test crashed: " + ex.Message); failed++; }
			finally
			{
				try { CopyEngine.UpdateSettings(CopyEngine.DrawdownBuffer, CopyEngine.WarnDollars, savedFlatten, CopyEngine.AccountFilter); } catch { }
				try { Reset("end"); } catch { }
				try { if (md != null) md.Update -= OnMarketData; } catch { }
				try { if (mdBig != null) mdBig.Update -= OnMarketDataBig; } catch { }
				string summary = "SELF TEST done: " + passed + " passed, " + failed + " failed, " + skipped + " skipped" + (abort ? " (aborted)" : "");
				Say(summary);
				try
				{
					string dir = Path.Combine(CopyEngine.Folder, "selftest");
					Directory.CreateDirectory(dir);
					File.WriteAllText(Path.Combine(dir, DateTime.Now.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture) + ".txt"), report.ToString(), Encoding.UTF8);
				}
				catch { }
				CopyEngine.SelfTestDone(summary, failed == 0);
				running = false;
			}
		}

		// ================================================================ scenario plumbing
		private static void Scenario(int n, string title, Func<bool> body)
		{
			if (abort) { Skip(n, title, "aborted"); return; }
			DateTime t0 = DateTime.Now;
			Say("--- " + n + ". " + title);
			bool ok;
			try { ok = body(); }
			catch (Exception ex) { ok = false; Say("    exception: " + ex.Message); }
			double secs = (DateTime.Now - t0).TotalSeconds;
			if (ok) { passed++; Say("    PASS " + n + " " + title + " (" + secs.ToString("0.0") + " s)"); }
			else { failed++; Say("    FAIL " + n + " " + title + " (" + secs.ToString("0.0") + " s)"); }
		}

		private static void Skip(int n, string title, string why)
		{
			skipped++;
			Say("    SKIP " + n + " " + title + ": " + why);
		}

		private static bool Fail(string why) { Say("    " + why); return false; }

		private static bool Wait(Func<bool> cond, double seconds) { return Wait(cond, seconds, null); }

		private static bool Wait(Func<bool> cond, double seconds, string what)
		{
			DateTime until = DateTime.Now.AddSeconds(seconds);
			while (DateTime.Now < until)
			{
				if (abort) return false;
				try { if (cond()) return true; } catch { }
				Thread.Sleep(250);
			}
			if (what != null) Say("    timeout after " + seconds + " s waiting for: " + what + " | now " + State());
			return false;
		}

		/// <summary>Everything flat and empty on the three accounts, then a quiet moment so nothing is in flight.</summary>
		private static void Reset(string when)
		{
			CopyEngine.FlattenAll("self test reset " + when, false);
			foreach (Account a in new[] { leader, f1, f2 })
			{
				List<Order> w = Working(a).Concat(Working(a, big)).ToList();
				if (w.Count > 0) { try { a.Cancel(w); } catch { } }
				if (PositionOf(a) != null) { try { a.Flatten(new[] { instr }); } catch { } }
				if (big.FullName != instr.FullName && PositionOf(a, big) != null) { try { a.Flatten(new[] { big }); } catch { } }
			}
			if (!Wait(() => Pos(leader) == 0 && Pos(f1) == 0 && Pos(f2) == 0 && Working(leader).Count == 0 && Working(f1).Count == 0 && Working(f2).Count == 0
				&& Pos(leader, big) == 0 && Pos(f1, big) == 0 && Pos(f2, big) == 0, 20, "reset to flat"))
				Say("    reset did not reach flat; the next scenario may be affected");
			if (CopyEngine.LeaderName != "Sim101") { CopyEngine.SetLeader("Sim101"); Say("    leader set back to Sim101"); }
			Thread.Sleep(6500);		// past the transition window
		}

		private static void Say(string line)
		{
			CopyEngine.Log("selftest " + line);
			report.AppendLine(DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + " " + line);
		}

		private static string State()
		{
			return "Sim101 " + Pos(leader) + "/" + Working(leader).Count + "o, Sim201 " + Pos(f1) + "/" + Working(f1).Count + "o, Sim301 " + Pos(f2) + "/" + Working(f2).Count + "o";
		}

		/// <summary>Card on the chart asking the trader to push the Sim feed, then wait for the condition.</summary>
		private static bool AskMarket(string direction, double toPrice, string why, Func<bool> cond, double seconds)
		{
			return AskMarket(instr, direction, toPrice, why, cond, seconds);
		}

		private static bool AskMarket(Instrument i, string direction, double toPrice, string why, Func<bool> cond, double seconds)
		{
			string key = "selftest-market";
			double now = i.FullName == instr.FullName ? lastPrice : lastBig;
			string text = "Push " + i.FullName + " " + direction + " past " + toPrice + " (now " + now + "), " + why + ". Waiting up to " + seconds + " s.";
			Say("    NEEDS YOU: " + text);
			CopyEngine.Notice("Self test: market " + direction, text, key);
			bool ok = Wait(cond, seconds, "the market to go " + direction + " past " + toPrice);
			CopyEngine.ClearNotice(key);
			return ok;
		}

		private static bool IsMicro()
		{
			string n = instr.MasterInstrument.Name;
			return n.Length == 3 && n.StartsWith("M", StringComparison.OrdinalIgnoreCase);
		}

		private static bool AllRuled()
		{
			var snap = CopyEngine.Snapshot();
			return new[] { "Sim101", "Sim201", "Sim301" }.All(n => snap.Any(a => a.Name == n && a.Rules != null && a.Size != AccountSize.Unknown));
		}

		private static int Locked(string reason)
		{
			return CopyEngine.Snapshot().Count(a => (a.Name == "Sim101" || a.Name == "Sim201" || a.Name == "Sim301") && a.State == AccountState.Locked && a.LockReason == reason);
		}

		/// <summary>v0.2.7: the drawdown buffer switches to micros only instead of locking.</summary>
		private static int MicroOnlyCount()
		{
			return CopyEngine.Snapshot().Count(a => (a.Name == "Sim101" || a.Name == "Sim201" || a.Name == "Sim301") && a.MicroOnly);
		}

		// ================================================================ account helpers
		private static void OnMarketData(object sender, MarketDataEventArgs e)
		{
			if (e.MarketDataType == MarketDataType.Last && e.Price > 0) lastPrice = e.Price;
		}

		private static void OnMarketDataBig(object sender, MarketDataEventArgs e)
		{
			if (e.MarketDataType == MarketDataType.Last && e.Price > 0) lastBig = e.Price;
		}

		private static double Tick(int ticks)
		{
			double px = lastPrice + ticks * instr.MasterInstrument.TickSize;
			return instr.MasterInstrument.RoundToTickSize(px);
		}

		private static bool Near(double a, double b) { return Math.Abs(a - b) < instr.MasterInstrument.TickSize / 2; }

		private static Position PositionOf(Account a) { return PositionOf(a, instr); }

		private static Position PositionOf(Account a, Instrument i)
		{
			lock (a.Positions) return a.Positions.FirstOrDefault(p => p.Instrument.FullName == i.FullName && p.MarketPosition != MarketPosition.Flat);
		}

		private static int Pos(Account a) { return Pos(a, instr); }

		private static int Pos(Account a, Instrument i)
		{
			Position p = PositionOf(a, i);
			return p == null ? 0 : p.MarketPosition == MarketPosition.Long ? p.Quantity : -p.Quantity;
		}

		private static List<Order> Working(Account a) { return Working(a, instr); }

		private static List<Order> Working(Account a, Instrument i)
		{
			lock (a.Orders)
				return a.Orders.Where(o => o.Instrument.FullName == i.FullName && (o.OrderState == OrderState.Working || o.OrderState == OrderState.Accepted || o.OrderState == OrderState.PartFilled)).ToList();
		}

		private static List<Order> CopyStops(Account a)
		{
			return Working(a).Where(o => o.Name != null && o.Name.StartsWith("Copy") && (o.OrderType == OrderType.StopMarket || o.OrderType == OrderType.StopLimit)).ToList();
		}

		private static List<Order> CopyLimits(Account a)
		{
			return Working(a).Where(o => o.Name != null && o.Name.StartsWith("Copy") && o.OrderType == OrderType.Limit).ToList();
		}

		private static int OrderCount(Account a)
		{
			lock (a.Orders) return a.Orders.Count(o => o.Instrument.FullName == instr.FullName);
		}

		private static void Submit(Account a, OrderAction action, OrderType type, int qty, double limit, double stop, string name)
		{
			Submit(a, instr, action, type, qty, limit, stop, name);
		}

		private static void Submit(Account a, Instrument i, OrderAction action, OrderType type, int qty, double limit, double stop, string name)
		{
			Order o = a.CreateOrder(i, action, type, OrderEntry.Manual, TimeInForce.Day, qty, limit, stop, "", name, Core.Globals.MaxDate, null);
			a.Submit(new[] { o });
			Say("    " + a.Name + " <- " + action + " " + qty + " " + i.FullName + " " + type + (limit > 0 ? " limit " + limit : "") + (stop > 0 ? " stop " + stop : "") + " '" + name + "'");
		}

		private static void Change(Order o, double limit, double stop, int qty)
		{
			o.LimitPriceChanged = limit;
			o.StopPriceChanged = stop;
			o.QuantityChanged = qty;
			o.Account.Change(new[] { o });
			Say("    " + o.Account.Name + " <- move '" + o.Name + "' to" + (limit > 0 ? " limit " + limit : "") + (stop > 0 ? " stop " + stop : ""));
		}
	}
}
