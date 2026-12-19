// AccountCycleButton v1.8.2 (2026-10-30)
// v1.8.2: every order the indicator sends is flagged OrderEntry.Manual (prop-firm rule; same as CrossTrade). Account.Flatten is NT's own manual path.
// v1.8.1: shutdown unhooks account events synchronously (the dispatcher path was skipped on chart reloads, leaving a dead
//         instance mirroring); dead instances ignore every event; engine ownership uses a 3 s heartbeat instead of a State check.
// v1.8.0: NO limit orders at all. Both exits are market flattens by the monitor: pass goal (FlattenTicks past it) and daily cap
//         (DayCapTicksShort under it). The dots show the two flatten prices for the selected account.
// v1.7.0: the daily cap is a market flatten only (no limit order; fires DayCapTicksShort ticks under the cap); the EvalGoal limit
//         always targets the pass goal. The two levels are drawn as dots at the price scale (OnRender): full colour = pass goal,
//         faded = daily cap; hollow at the panel edge when off screen. No lines, no price markers.
// v1.6.0: consistency rule. Daily cap = ProfitTarget x ConsistencyPct (1500 x 50% = $750). Day profit = today's realized +
//         unrealized (trading day rolls at SessionRollHour chart time). Exits are market flattens: FlattenTicks PAST the
//         pass goal, or DayCapTicksShort ticks UNDER the daily cap; backstop flatten 1 tick under the cap. Hitting the cap locks the
//         account (flatten, cancel, no mirroring) until the next trading day; hitting the pass goal still locks it for good.
// v1.5.2: fixed 'Collection was modified' when cancelling copies (NT raises the copy's event re-entrantly); cancels the engine sends are never mistaken for hand cancels.
// v1.5.1: adopts an identical resting Mirror order instead of creating a second one; warns when a Mirror order appears that this engine did not create (stale instance on another chart/tab).
// v1.5.0: linked sets keep an agreed price/size; moving ANY member (source or copy) moves the others; hand-cancelling a copy cancels the set;
//         ChaseSeconds after the first fill in a set, unfilled members are cancelled and sent to market ('MirrorChase').
// v1.4.6: only one instance per NinjaTrader process runs the goal monitor and mirroring (the 'engine'); other instances just cycle accounts.
// v1.4.5: source flat -> others closed with a market order and only mirrored exit copies cancelled; resting entry orders are left alone.
// v1.4.4: limit/stop orders are copied only once they carry an OrderId; an id-less entry (market order) is matched by shape for 5 s.
// v1.4.3: source orders tracked by account + OrderId (NT hands out a new Order object after a change; the reference key duplicated copies on a move).
// v1.4.2: every account (sim included) must be on a connected connection (Playback101 without one crashed CreateOrder); each mirror copy is attempted separately.
// v1.4.1: test mode switches on by itself when no live account is connected; sim accounts recognised by connection name too; account roster printed.
// v1.4.0: ShowButton (hotkey-only use) and TestMode (cycle/mirror/goal use the Sim accounts, for the Simulated Data Feed).
// A button on the chart (or inside the Chart Trader panel) that shows the last 6 characters of the account
// currently selected in Chart Trader.  Each click switches Chart Trader to the next account (alphabetical,
// wrapping around) among the CONNECTED live accounts: Sim*/Playback* accounts and accounts whose connection
// is not connected are skipped, and an optional name filter narrows the list further.  The label follows the
// Chart Trader selector, so changing the account there updates the button too.  Optional hotkey Ctrl+Shift+8
// does the same (for external macros); it is caught at the window-message level (WM_KEYDOWN hook on the chart
// window) so it works whatever WPF element has focus.  No plots, no calculations.
//
// Eval goal (v1.2.0, off by default): for each account named in "Goal accounts" the indicator watches
// account value = broker cash value + unrealized P&L (computed here from live prices).  If the account holds a
// position in THIS chart's instrument it keeps a limit order ("EvalGoal") at the price where the account value
// (v1.8.0: no limit orders, market flattens only) and draws that price as
// a dashed line (selected account only).  As a backstop it flattens the whole account once the value is
// FlattenTicks past the goal.  When the goal order fills, remaining working orders on that instrument are
// cancelled (no stray stop can reverse the position); when the position closes some other way, the goal order
// is cancelled.  An account whose value is at/above its goal is PASSED and LOCKED OUT: any position it still has
// is flattened, any order that appears on it is cancelled, it is never a mirror target, until the indicator
// reloads (and on reload it is immediately PASSED again while its value stays above the goal).
//
// Mirror / trade copier (v1.3.0, off by default): every account in the mirror group is a peer.  Any order a
// user (or ATM) places on one of them is copied 1:1 to the others ("Mirror" orders, OCO links preserved per
// account): limit/stop orders once accepted, market orders at once; moves and size changes follow; cancels
// cancel the copies; moving a COPY moves the source and the other copies too (any member is a peer).  ChaseSeconds
// after the first fill in a set the unfilled members go to market.  An order that goes AGAINST the source account's position is an exit: it is copied only
// to accounts that hold a position (size capped), and queued for accounts that are still flat until their own
// entry fills.  When any mirrored account goes flat, two seconds later the others still holding that
// instrument are closed at market and their mirrored exit copies cancelled (resting entries stay).  EvalGoal orders are never mirrored, PASSED accounts and accounts the indicator
// itself just flattened are excluded, so one account passing its eval never closes the others.  On reload the
// indicator adopts existing Mirror orders that match a working source order instead of duplicating them.
// Not mirrored: the Reverse button beyond flattening (copies only flatten), orders on accounts outside the group.
// v1.1.0: live-connected filter + AccountFilter, hotkey moved from Ctrl+Shift+Tab to Ctrl+Shift+8 via HwndSource hook.

#region Using declarations
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Serialization;
using NinjaTrader.Cbi;
using NinjaTrader.Gui;
using NinjaTrader.Gui.Chart;
using NinjaTrader.Gui.Tools;
using NinjaTrader.NinjaScript;
using NinjaTrader.NinjaScript.DrawingTools;
#endregion

namespace NinjaTrader.NinjaScript.Indicators.Evan
{
	public enum AccountCycleButtonPlacement
	{
		ChartTopLeft,
		ChartTopRight,
		ChartBottomLeft,
		ChartBottomRight,
		ChartTraderPanel
	}

	public class AccountCycleButton : Indicator
	{
		private const string GoalTag   = "EvalGoal";
		private static readonly object engineLock = new object();
		private static AccountCycleButton engine;					// the one instance that monitors goals and mirrors
		private static DateTime engineBeat = DateTime.MinValue;		// last tick of the engine; stale > 3 s = engine is gone
		private bool isEngine;
		private volatile bool dead;									// set at Terminated: ignore everything from then on
		private const string MirrorTag = "Mirror";

		private class MirrorEntry
		{
			public Order       Source;		// latest Order object seen for the source order
			public string      AccountName;
			public string      OrderId;		// broker id once known; the stable identity
			public DateTime    Created = DateTime.Now;
			public bool        Exit;
			public double      Limit, Stop;	// agreed values for the whole set
			public int         Qty;
			public DateTime    FirstFill = DateTime.MinValue;
			public bool        Chasing;
			public List<Order> Copies = new List<Order>();
		}

		private class PendingExit
		{
			public Account     Account;
			public MirrorEntry Entry;
		}

		private class FlatCheck
		{
			public DateTime   Due;
			public string     SourceName;
			public Instrument Instrument;
		}

		private Button          button;
		private TextBlock       status;
		private StackPanel      panel;
		private Chart           chartWindow;
		private HwndSource      hwndSource;
		private DispatcherTimer timer;
		private AccountSelector selector;
		private Grid            chartTraderGrid;
		private RowDefinition   chartTraderRow;
		private string          lastLabel;
		private string          lastListKey;
		private string          lastRoster;
		private string          lastStatus;
		private string          lastMirrorKey;
		private double          markPass = double.NaN;		// selected account: price that passes the eval (this instrument)
		private double          markCap  = double.NaN;		// selected account: price where today's cap flatten fires
		private SharpDX.Direct2D1.SolidColorBrush dxPass, dxCap;
		private bool            warnedNoGoalAccounts;
		private bool            mirrorAdopted;

		private readonly object                       goalLock      = new object();
		private readonly Dictionary<string, DateTime> lastFlatten   = new Dictionary<string, DateTime>();
		private readonly Dictionary<string, DateTime> suppressUntil = new Dictionary<string, DateTime>();
		private readonly HashSet<string>              passed        = new HashSet<string>();
		private readonly HashSet<string>              warned        = new HashSet<string>();
		private readonly Dictionary<string, DateTime> lastGoalLog   = new Dictionary<string, DateTime>();
		private readonly Dictionary<string, double>   dayStart      = new Dictionary<string, double>();	// account value at the start of the trading day
		private readonly Dictionary<string, string>   dayKeyOf      = new Dictionary<string, string>();	// trading day the dayStart belongs to
		private readonly Dictionary<string, string>   dayDone       = new Dictionary<string, string>();	// account -> trading day on which it hit the cap
		private readonly List<Account>                hooked        = new List<Account>();

		private readonly object                         mirrorLock   = new object();
		private readonly List<MirrorEntry>              mirrored     = new List<MirrorEntry>();
		private readonly List<PendingExit>              pendingExits = new List<PendingExit>();
		private readonly List<FlatCheck>                flatChecks   = new List<FlatCheck>();
		private readonly HashSet<string>                pendingChange = new HashSet<string>();	// account|OrderId of changes we sent
		private readonly HashSet<string>                foreignWarned = new HashSet<string>();
		private readonly HashSet<string>                ourCancels    = new HashSet<string>();	// account|OrderId of cancels the engine sent
		private readonly Dictionary<string, DateTime>   chaseWaiting  = new Dictionary<string, DateTime>();	// cancels sent by the chase, awaiting confirmation
		private volatile List<Account>                  mirrorGroup  = new List<Account>();

		protected override void OnStateChange()
		{
			if (State == State.SetDefaults)
			{
				Description              = "Button showing the Chart Trader account (last 6 characters). Click it to switch to the next account. Optional eval-goal monitor and account mirroring.";
				Name                     = "AccountCycleButton";
				Calculate                = Calculate.OnBarClose;
				IsOverlay                = true;
				DisplayInDataBox         = false;
				PaintPriceMarkers        = false;
				IsSuspendedWhileInactive = false;

				Placement     = AccountCycleButtonPlacement.ChartTopRight;
				TextSize      = 13;
				ButtonWidth   = 72;
				MarginX       = 8;
				MarginY       = 8;
				BackColor     = Brushes.DimGray;
				TextColor     = Brushes.White;
				UseHotkey     = true;
				AccountFilter = string.Empty;
				ShowButton    = true;
				TestMode      = false;

				EnableGoal      = false;
				GoalAccounts    = string.Empty;
				GoalValue       = 26500;
				FlattenTicks    = 2;
				ShowGoalMarks   = true;
				GoalMarkColor   = Brushes.Gold;
				MarkSize        = 7;
				CashIncludesRealized = true;
				ProfitTarget    = 1500;
				ConsistencyPct  = 50;
				DayCapTicksShort = 3;
				SessionRollHour = 16;

				EnableMirror   = false;
				MirrorAccounts = string.Empty;
				ChaseSeconds   = 3;
				DebugLog       = true;
				MinCashValue   = 0;
			}
			else if (State == State.Historical)
			{
				if (ChartControl != null)
					ChartControl.Dispatcher.InvokeAsync(new Action(CreateButton));
			}
			else if (State == State.Terminated)
			{
				ShutdownCore();                                            // never depends on the chart still being there
				if (ChartControl != null)
					ChartControl.Dispatcher.InvokeAsync(new Action(RemoveButton));
			}
		}

		protected override void OnBarUpdate()
		{
		}

		// no label in the chart's top-left corner (same as the other Evan indicators)
		public override string DisplayName => State == State.SetDefaults ? Name : string.Empty;

		#region Button creation / removal (UI thread)
		private void CreateButton()
		{
			if (button != null || State == State.Terminated || ChartControl == null)
				return;

			chartWindow = Window.GetWindow(ChartControl.Parent) as Chart;
			if (chartWindow != null)
			{
				selector = chartWindow.FindFirst("ChartTraderControlAccountSelector") as AccountSelector;
				if (UseHotkey)
				{
					hwndSource = PresentationSource.FromVisual(chartWindow) as HwndSource;
					if (hwndSource != null)
						hwndSource.AddHook(WndProc);
					else
						Print(Name + ": could not hook the chart window for the hotkey.");
				}
			}

			button = new Button
			{
				Content     = "...",
				FontSize    = TextSize,
				FontWeight  = FontWeights.Bold,
				MinWidth    = ButtonWidth,
				Padding     = new Thickness(6, 2, 6, 2),
				Background  = BackColor,
				Foreground  = TextColor,
				BorderBrush = TextColor,
				Cursor      = System.Windows.Input.Cursors.Hand,
				ToolTip     = "Chart Trader account. Click to switch to the next account.",
				IsTabStop   = false,
				Focusable   = false
			};
			button.Click += OnClick;

			status = new TextBlock
			{
				Text          = string.Empty,
				FontSize      = Math.Max(8, TextSize - 2),
				Foreground    = TextColor,
				Background    = BackColor,
				Padding       = new Thickness(4, 1, 4, 1),
				TextAlignment = TextAlignment.Center,
				ToolTip       = "Account value (cash + unrealized) / eval goal for the selected account",
				Visibility    = EnableGoal || EnableMirror ? Visibility.Visible : Visibility.Collapsed
			};

			panel = new StackPanel
			{
				Orientation = Orientation.Vertical,
				Margin      = new Thickness(MarginX, MarginY, MarginX, MarginY)
			};
			panel.Children.Add(button);
			panel.Children.Add(status);

			if (!ShowButton)
			{
				// hotkey-only: controls exist (label/status logic keeps working) but are never shown
			}
			else if (Placement == AccountCycleButtonPlacement.ChartTraderPanel)
			{
				ChartTrader chartTrader = chartWindow == null ? null : chartWindow.FindFirst("ChartWindowChartTraderControl") as ChartTrader;
				chartTraderGrid = chartTrader == null ? null : chartTrader.Content as Grid;
				if (chartTraderGrid != null)
				{
					chartTraderRow = new RowDefinition { Height = new GridLength(1, GridUnitType.Auto) };
					chartTraderGrid.RowDefinitions.Add(chartTraderRow);
					Grid.SetRow(panel, chartTraderGrid.RowDefinitions.Count - 1);
					panel.HorizontalAlignment  = HorizontalAlignment.Stretch;
					button.HorizontalAlignment = HorizontalAlignment.Stretch;
					chartTraderGrid.Children.Add(panel);
				}
				else
				{
					Print(Name + ": Chart Trader panel not found, placing the button on the chart instead.");
					AddOverlay(AccountCycleButtonPlacement.ChartTopRight);
				}
			}
			else
				AddOverlay(Placement);

			RefreshLabel();
			timer = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, OnTimer, ChartControl.Dispatcher);
			timer.Start();
		}

		private void AddOverlay(AccountCycleButtonPlacement p)
		{
			bool left = p == AccountCycleButtonPlacement.ChartTopLeft || p == AccountCycleButtonPlacement.ChartBottomLeft;
			bool top  = p == AccountCycleButtonPlacement.ChartTopLeft || p == AccountCycleButtonPlacement.ChartTopRight;
			panel.HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
			panel.VerticalAlignment   = top ? VerticalAlignment.Top : VerticalAlignment.Bottom;
			UserControlCollection.Add(panel);
		}

		// synchronous part of the shutdown: release the engine, unhook accounts, stop the timer
		private void ShutdownCore()
		{
			dead = true;
			lock (engineLock)
			{
				if (engine == this)
				{
					engine = null;
					engineBeat = DateTime.MinValue;
				}
			}
			isEngine = false;
			List<Account> toUnhook;
			lock (goalLock)
			{
				toUnhook = hooked.ToList();
				hooked.Clear();
			}
			foreach (Account a in toUnhook)
			{
				try
				{
					a.OrderUpdate    -= OnOrderUpdate;
					a.PositionUpdate -= OnPositionUpdate;
				}
				catch (Exception ex)
				{
					Print(Name + ": unhook failed: " + ex.Message);
				}
			}
			DispatcherTimer t = timer;
			if (t != null)
			{
				timer = null;
				try { t.Dispatcher.InvokeAsync(() => t.Stop()); }
				catch (Exception ex) { Print(Name + ": timer stop failed: " + ex.Message); }
			}
		}

		private void RemoveButton()
		{
			if (timer != null)
			{
				timer.Stop();
				timer = null;
			}
			if (hwndSource != null)
			{
				hwndSource.RemoveHook(WndProc);
				hwndSource = null;
			}
			chartWindow = null;

			ShutdownCore();                                                // idempotent: covers the case where Terminated had a chart
			lock (mirrorLock)
			{
				if (mirrored.Count > 0)
					Print(Name + ": indicator removed; existing Mirror orders stay on their accounts and will be re-adopted on reload.");
				mirrored.Clear();
				pendingExits.Clear();
				flatChecks.Clear();
				pendingChange.Clear();
				chaseWaiting.Clear();
				ourCancels.Clear();
			}

			if (button == null)
				return;
			button.Click -= OnClick;
			try
			{
				if (chartTraderGrid != null)
				{
					chartTraderGrid.Children.Remove(panel);
					if (chartTraderRow != null)
						chartTraderGrid.RowDefinitions.Remove(chartTraderRow);
				}
				else
					UserControlCollection.Remove(panel);
			}
			catch (Exception ex)
			{
				Print(Name + ": remove failed: " + ex.Message);
			}
			chartTraderGrid = null;
			chartTraderRow  = null;
			button          = null;
			status          = null;
			panel           = null;
			selector        = null;
		}
		#endregion

		#region Button behaviour
		private void OnTimer(object sender, EventArgs e)
		{
			if (dead || State == State.Terminated)
				return;
			RefreshLabel();
			lock (engineLock)
			{
				if (isEngine)
					engineBeat = DateTime.Now;                              // heartbeat
				else if (engine == null || engine.dead || engine.State == State.Terminated || (DateTime.Now - engineBeat).TotalSeconds > 3)
				{
					engine = this;
					engineBeat = DateTime.Now;
					isEngine = true;
					Print(Name + ": this instance (" + Instrument.FullName + " " + BarsPeriod + ") is the engine for goal monitoring and mirroring.");
				}
			}
			if (!isEngine)
			{
				UpdateStatus("engine on another chart");
				return;
			}
			try
			{
				if (EnableMirror)
					MirrorTick();
				if (EnableGoal)
					MonitorGoals();
				else if (EnableMirror)
					UpdateStatus("mirror " + mirrorGroup.Count);
			}
			catch (Exception ex)
			{
				Print(Name + ": timer error: " + ex.Message);
			}
		}

		private void RefreshLabel()
		{
			if (button == null)
				return;
			if (selector == null && chartWindow != null)
				selector = chartWindow.FindFirst("ChartTraderControlAccountSelector") as AccountSelector;
			Account current = selector == null ? null : selector.SelectedAccount;
			string  name    = current == null ? null : current.Name;
			string  label   = name == null ? "no acct" : (name.Length > 6 ? name.Substring(name.Length - 6) : name);
			if (label == lastLabel)
				return;
			lastLabel      = label;
			button.Content = label;
			button.ToolTip = (name ?? "No Chart Trader account found") + ". Click to switch to the next account.";
		}

		private void OnClick(object sender, RoutedEventArgs e)
		{
			CycleAccount();
		}

		// Window-message hook: Ctrl+Shift+8 pressed while this chart window is the active window.
		private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
		{
			const int WM_KEYDOWN = 0x0100, WM_SYSKEYDOWN = 0x0104;
			if (msg != WM_KEYDOWN && msg != WM_SYSKEYDOWN)
				return IntPtr.Zero;
			if ((int)wParam.ToInt64() != KeyInterop.VirtualKeyFromKey(Key.D8))
				return IntPtr.Zero;
			if (Keyboard.Modifiers != (ModifierKeys.Control | ModifierKeys.Shift))
				return IntPtr.Zero;
			if (((lParam.ToInt64() >> 30) & 1) == 1)                     // key auto-repeat, already handled
				return IntPtr.Zero;
			if (ChartControl == null || !ChartControl.IsVisible)         // another tab of this window owns the key
				return IntPtr.Zero;
			handled = true;
			CycleAccount();
			return IntPtr.Zero;
		}

		private static string[] Fragments(string list)
		{
			return (list ?? string.Empty).Split(',', ';').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
		}

		private static bool IsConnected(Account a)
		{
			return a.Connection != null && a.Connection.Status == ConnectionStatus.Connected;
		}

		private static string ConnName(Account a)
		{
			try { return a.Connection != null && a.Connection.Options != null ? a.Connection.Options.Name : "(no connection)"; }
			catch { return "(no connection)"; }
		}

		// sim account: Sim*/Playback* name, or any account living on a simulated / playback connection
		private static bool IsSim(Account a)
		{
			if (a.Name.StartsWith("Sim", StringComparison.OrdinalIgnoreCase) || a.Name.StartsWith("Playback", StringComparison.OrdinalIgnoreCase))
				return true;
			string cn = ConnName(a);
			return cn.IndexOf("Simulat", StringComparison.OrdinalIgnoreCase) >= 0 || cn.IndexOf("Playback", StringComparison.OrdinalIgnoreCase) >= 0;
		}

		// every account must sit on a connected connection (an account without one cannot create orders)
		private static bool IsUsable(Account a)
		{
			return IsConnected(a) && !a.Name.Equals("Backtest", StringComparison.OrdinalIgnoreCase);
		}

		// test mode: switched on, or no live account is connected at all (Simulated Data Feed only)
		private bool InTestMode()
		{
			if (TestMode)
				return true;
			lock (Account.All)
				return !Account.All.Any(a => !IsSim(a) && IsConnected(a));
		}

		private void PrintRoster()
		{
			string roster;
			lock (Account.All)
				roster = string.Join(" | ", Account.All.Select(a => a.Name + " [" + ConnName(a) + ": " + (a.Connection == null ? "?" : a.Connection.Status.ToString()) + (IsSim(a) ? ", sim" : "") + "]"));
			if (roster == lastRoster)
				return;
			lastRoster = roster;
			Print(Name + ": accounts known to NinjaTrader: " + (roster.Length == 0 ? "(none)" : roster));
		}

		// Connected live accounts, alphabetical.  Sim*/Playback* and accounts on a disconnected connection are
		// skipped; AccountFilter (comma-separated names or name fragments) narrows the list further.
		private List<Account> Candidates()
		{
			string[] wanted = Fragments(AccountFilter);
			PrintRoster();
			bool test = InTestMode();
			List<Account> list;
			lock (Account.All)
				list = Account.All.Where(a => IsUsable(a)
					&& (test ? IsSim(a) : !IsSim(a))
					&& (MinCashValue <= 0 || a.Get(AccountItem.CashValue, Currency.UsDollar) >= MinCashValue)
					&& (wanted.Length == 0 || wanted.Any(w => a.Name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)))
					.OrderBy(a => a.Name).ToList();
			string key = string.Join(", ", list.Select(a => a.Name));
			if (key != lastListKey)
			{
				lastListKey = key;
				Print(Name + (test ? (TestMode ? ": TEST MODE (switched on), sim accounts. cycling " : ": TEST MODE (no live account connected), sim accounts. cycling ") : ": cycling ") + list.Count + " account(s): " + (key.Length == 0 ? "(none)" : AccountsWithCash(list)));
			}
			return list;
		}

		private static string AccountsWithCash(IEnumerable<Account> list)
		{
			return string.Join(", ", list.Select(a => a.Name + " ($" + a.Get(AccountItem.CashValue, Currency.UsDollar).ToString("N0") + ")"));
		}

		private void CycleAccount()
		{
			if (selector == null)
			{
				Print(Name + ": Chart Trader account selector not found on this chart.");
				return;
			}
			List<Account> accounts = Candidates();
			if (accounts.Count == 0)
			{
				Print(Name + ": nothing to cycle (see the account list above; check Account filter / Minimum cash value).");
				return;
			}
			Account current = selector.SelectedAccount;
			int idx = current == null ? -1 : accounts.FindIndex(a => a.Name == current.Name);
			Account next = accounts[(idx + 1) % accounts.Count];
			selector.SelectedAccount = next;
			RefreshLabel();
		}
		#endregion

		#region Shared account helpers
		private void HookAccount(Account acct)
		{
			if (dead)
				return;
			lock (goalLock)
			{
				if (hooked.Any(a => a.Name == acct.Name))
					return;
				hooked.Add(acct);
			}
			acct.OrderUpdate    += OnOrderUpdate;
			acct.PositionUpdate += OnPositionUpdate;
		}

		private static bool IsWorking(Order o)
		{
			return o != null && (o.OrderState == OrderState.Working || o.OrderState == OrderState.Accepted || o.OrderState == OrderState.PartFilled);
		}

		private static bool IsDead(Order o)
		{
			return o == null || o.OrderState == OrderState.Filled || o.OrderState == OrderState.Cancelled || o.OrderState == OrderState.Rejected || o.OrderState == OrderState.Unknown;
		}

		private static Position PositionOf(Account acct, Instrument instrument)
		{
			lock (acct.Positions)
				return acct.Positions.FirstOrDefault(p => p.MarketPosition != MarketPosition.Flat && p.Instrument.FullName == instrument.FullName);
		}

		private bool IsPassed(Account acct)
		{
			lock (goalLock)
				return passed.Contains(acct.Name);
		}

		// trading day key: the calendar day, rolled forward once the session re-opens (SessionRollHour chart time)
		private string DayKey()
		{
			DateTime t = DateTime.Now;
			if (t.Hour >= SessionRollHour)
				t = t.AddDays(1);
			return t.ToString("yyyy-MM-dd");
		}

		private bool IsDayDone(Account acct)
		{
			lock (goalLock)
			{
				string k;
				return dayDone.TryGetValue(acct.Name, out k) && k == DayKey();
			}
		}

		// locked = passed for good, or done for today (consistency cap)
		private bool IsLocked(Account acct)
		{
			return IsPassed(acct) || IsDayDone(acct);
		}

		private void MarkDayDone(Account acct, string how)
		{
			string dk = DayKey();
			lock (goalLock)
			{
				string k;
				if (dayDone.TryGetValue(acct.Name, out k) && k == dk)
					return;
				dayDone[acct.Name] = dk;
			}
			Print(Name + ": " + acct.Name + " DAILY CAP reached (" + how + "). Locked out until the next trading day: positions flattened, new orders cancelled, no mirroring into it.");
		}

		// after the indicator itself flattens an account, ignore that account's order/position events briefly
		private void Suppress(Account acct)
		{
			lock (goalLock)
				suppressUntil[acct.Name] = DateTime.Now.AddSeconds(5);
		}

		private bool IsSuppressed(Account acct)
		{
			lock (goalLock)
			{
				DateTime until;
				return suppressUntil.TryGetValue(acct.Name, out until) && DateTime.Now < until;
			}
		}

		// account events arrive on worker threads
		private void OnOrderUpdate(object sender, OrderEventArgs e)
		{
			if (dead || !isEngine)
				return;
			try
			{
				if (e.Order == null)
					return;
				if (DebugLog && EnableMirror)
					Print(string.Format("{0}: event {1} '{2}' {3} {4} {5} {6} limit {7} stop {8} -> {9} [id {10}]", Name, e.Order.Account.Name, e.Order.Name,
						e.Order.OrderAction, e.Order.OrderType, e.Order.Quantity, e.Order.Instrument.FullName, e.Order.LimitPrice, e.Order.StopPrice, e.OrderState, e.Order.OrderId));
				if (EnableGoal)
					GoalOrderEvent(e);
				if (EnableMirror)
					MirrorOrderEvent(e);
			}
			catch (Exception ex)
			{
				Print(Name + ": order event error: " + ex.Message);
			}
		}

		private void OnPositionUpdate(object sender, PositionEventArgs e)
		{
			if (dead || !isEngine)
				return;
			try
			{
				if (e.Position == null)
					return;
				if (EnableMirror)
					MirrorPositionEvent(e);
			}
			catch (Exception ex)
			{
				Print(Name + ": position event error: " + ex.Message);
			}
		}
		#endregion

		#region Eval goal monitor
		// "Goal accounts" entries: name or name fragment, optionally "=goal" (no thousands separators), split on , or ;
		private List<KeyValuePair<Account, double>> GoalAccountList()
		{
			var result = new List<KeyValuePair<Account, double>>();
			if (Fragments(GoalAccounts).Length == 0)
			{
				foreach (Account a in Candidates())
					result.Add(new KeyValuePair<Account, double>(a, GoalValue));
				return result;
			}
			foreach (string entry in Fragments(GoalAccounts))
			{
				string frag = entry;
				double goal = GoalValue;
				int eq = entry.IndexOf('=');
				if (eq > 0)
				{
					frag = entry.Substring(0, eq).Trim();
					double g;
					if (double.TryParse(entry.Substring(eq + 1).Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out g) && g > 0)
						goal = g;
				}
				List<Account> matches;
				lock (Account.All)
					matches = Account.All.Where(a => IsUsable(a) && a.Name.IndexOf(frag, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
				foreach (Account a in matches)
					if (!result.Any(kv => kv.Key.Name == a.Name))
						result.Add(new KeyValuePair<Account, double>(a, goal));
			}
			if (result.Count == 0 && !warnedNoGoalAccounts)
			{
				warnedNoGoalAccounts = true;
				Print(Name + ": Eval goal is enabled but no connected account matches 'Goal accounts' = \"" + GoalAccounts + "\".");
			}
			return result;
		}

		// value = cash + unrealized of every position (live last price); pos/unrThis = this chart's instrument
		private bool AccountValue(Account acct, out double value, out Position pos, out double unrThis)
		{
			value   = acct.Get(AccountItem.CashValue, Currency.UsDollar);
			if (!CashIncludesRealized)
				value += acct.Get(AccountItem.RealizedProfitLoss, Currency.UsDollar);
			pos     = null;
			unrThis = 0;
			List<Position> positions;
			lock (acct.Positions)
				positions = acct.Positions.Where(p => p.MarketPosition != MarketPosition.Flat).ToList();
			foreach (Position p in positions)
			{
				double last = double.NaN;
				if (p.Instrument.MarketData != null && p.Instrument.MarketData.Last != null)
					last = p.Instrument.MarketData.Last.Price;
				else if (p.Instrument.FullName == Instrument.FullName && CurrentBar >= 0)
					last = Close[0];
				if (double.IsNaN(last) || last <= 0)
				{
					string k = acct.Name + "|" + p.Instrument.FullName;
					if (warned.Add(k))
						Print(Name + ": no live price for " + p.Instrument.FullName + " on " + acct.Name + " (open a chart or Market Analyzer row for it); goal monitor paused for that account.");
					return false;
				}
				double u = p.GetUnrealizedProfitLoss(PerformanceUnit.Currency, last);
				value += u;
				if (p.Instrument.FullName == Instrument.FullName)
				{
					pos     = p;
					unrThis = u;
				}
			}
			return true;
		}

		private void MonitorGoals()
		{
			string selName    = selector != null && selector.SelectedAccount != null ? selector.SelectedAccount.Name : null;
			string selStatus  = null;
			double selPass    = double.NaN;
			double selCap     = double.NaN;
			double pointValue = Instrument.MasterInstrument.PointValue;
			double tickValue  = pointValue * TickSize;
			double cap        = ConsistencyPct > 0 && ProfitTarget > 0 ? ProfitTarget * ConsistencyPct / 100.0 : 0;
			string dk         = DayKey();

			foreach (KeyValuePair<Account, double> kv in GoalAccountList())
			{
				Account acct  = kv.Key;
				double  goal  = kv.Value;
				bool    isSel = acct.Name == selName;
				HookAccount(acct);

				if (IsPassed(acct))
				{
					if (isSel) selStatus = "PASSED " + goal.ToString("N0");
					EnforceLockout(acct);
					continue;
				}

				double value, unrThis;
				Position pos;
				if (!AccountValue(acct, out value, out pos, out unrThis))
				{
					if (isSel) selStatus = "no price data";
					continue;
				}
				// day profit: today's realized + unrealized, measured from the value at the start of the trading day
				string prevKey;
				dayKeyOf.TryGetValue(acct.Name, out prevKey);
				if (prevKey != dk)
				{
					dayKeyOf[acct.Name]  = dk;
					dayStart[acct.Name]  = prevKey == null ? value - acct.Get(AccountItem.RealizedProfitLoss, Currency.UsDollar) : value;
				}
				double dayProfit = value - dayStart[acct.Name];
				if (isSel)
					selStatus = value.ToString("N0") + " / " + goal.ToString("N0") + (cap > 0 ? "  day " + dayProfit.ToString("+0;-0") + " / " + cap.ToString("N0") : string.Empty);

				DateTime lastLog;
				bool first = !lastGoalLog.TryGetValue(acct.Name, out lastLog);
				if (first || (DebugLog && (DateTime.Now - lastLog).TotalSeconds >= 30))
				{
					lastGoalLog[acct.Name] = DateTime.Now;
					Print(string.Format("{0}: {1} cash {2:N2} realized {3:N2} unrealized(NT) {4:N2} -> value {5:N2} / goal {6:N2}, day {8:N2} / cap {9:N2}, {7}", Name, acct.Name,
						acct.Get(AccountItem.CashValue, Currency.UsDollar), acct.Get(AccountItem.RealizedProfitLoss, Currency.UsDollar),
						acct.Get(AccountItem.UnrealizedProfitLoss, Currency.UsDollar), value, goal,
						pos == null ? "no position in " + Instrument.FullName : pos.MarketPosition + " " + pos.Quantity + " @ " + pos.AveragePrice + " unrealized " + unrThis.ToString("N2"),
						dayProfit, cap));
				}

				List<Instrument> open;
				lock (acct.Positions)
					open = acct.Positions.Where(p => p.MarketPosition != MarketPosition.Flat).Select(p => p.Instrument).ToList();

				if (open.Count == 0 && value >= goal)
				{
					MarkPassed(acct, "value " + value.ToString("N2") + " at/above goal, flat");
					EnforceLockout(acct);
					continue;
				}

				int qty = pos == null ? 1 : pos.Quantity;
				if (IsDayDone(acct))
				{
					if (isSel) selStatus = "DAY DONE " + dayProfit.ToString("+0;-0") + " / " + cap.ToString("N0");
					EnforceLockout(acct);
					continue;
				}
				if (cap > 0 && open.Count == 0 && dayProfit >= cap - tickValue)
				{
					MarkDayDone(acct, "day profit " + dayProfit.ToString("N2") + " at the cap, flat");
					EnforceLockout(acct);
					continue;
				}
				bool passNow = FlattenTicks > 0 && open.Count > 0 && value >= goal + FlattenTicks * tickValue * qty;
				bool dayNow  = cap > 0 && open.Count > 0 && dayProfit >= cap - DayCapTicksShort * tickValue * qty;   // flatten under the cap
				if (passNow || dayNow)
				{
					DateTime last;
					if (!lastFlatten.TryGetValue(acct.Name, out last) || (DateTime.Now - last).TotalSeconds > 10)
					{
						lastFlatten[acct.Name] = DateTime.Now;
						Print(string.Format("{0}: {1} {2} -> FLATTEN {3}", Name, acct.Name,
							passNow ? string.Format("value {0:N2} >= goal {1:N2} + {2} ticks", value, goal, FlattenTicks)
							        : string.Format("day profit {0:N2} within {1} ticks of the cap {2:N2}", dayProfit, DayCapTicksShort, cap),
							string.Join(", ", open.Select(i => i.FullName))));
						Suppress(acct);
						acct.Flatten(open);
						if (passNow)
							MarkPassed(acct, "flattened at " + value.ToString("N2"));
						else
							MarkDayDone(acct, "flattened at day profit " + dayProfit.ToString("N2"));
					}
					continue;
				}

				if (pos == null || !isSel)
					continue;

				// dots for the selected account: the two prices at which the monitor flattens this position
				int    side     = pos.MarketPosition == MarketPosition.Long ? 1 : -1;
				double needPass = (goal + FlattenTicks * tickValue * pos.Quantity) - (value - unrThis);
				selPass = Instrument.MasterInstrument.RoundToTickSize(RoundAway(pos.AveragePrice + side * needPass / (pos.Quantity * pointValue), side));
				if (cap > 0)
				{
					double needDay = (cap - DayCapTicksShort * tickValue * pos.Quantity) - (dayProfit - unrThis);
					selCap = Instrument.MasterInstrument.RoundToTickSize(RoundAway(pos.AveragePrice + side * needDay / (pos.Quantity * pointValue), -side));
				}
			}

			UpdateStatus(selStatus);
			UpdateMarks(selPass, selCap);
		}

		private double RoundAway(double price, int side)
		{
			double t = price / TickSize;
			double r = side == 1 ? Math.Ceiling(t - 1e-7) : Math.Floor(t + 1e-7);
			return r * TickSize;
		}

		private void MarkPassed(Account acct, string how)
		{
			lock (goalLock)
			{
				if (!passed.Add(acct.Name))
					return;
			}
			Print(Name + ": " + acct.Name + " PASSED (" + how + "). Locked out: positions are flattened, new orders cancelled, no mirroring into it.");
		}

		// PASSED account: nothing may be open or working on it
		private void EnforceLockout(Account acct)
		{
			List<Instrument> open;
			lock (acct.Positions)
				open = acct.Positions.Where(p => p.MarketPosition != MarketPosition.Flat).Select(p => p.Instrument).ToList();
			List<Order> working;
			lock (acct.Orders)
				working = acct.Orders.Where(o => IsWorking(o)).ToList();
			if (open.Count == 0 && working.Count == 0)
				return;
			DateTime last;
			if (lastFlatten.TryGetValue(acct.Name, out last) && (DateTime.Now - last).TotalSeconds < 5)
				return;
			lastFlatten[acct.Name] = DateTime.Now;
			Print(string.Format("{0}: {1} is PASSED but has {2} position(s) and {3} working order(s): flattening / cancelling (lockout)", Name, acct.Name, open.Count, working.Count));
			Suppress(acct);
			if (working.Count > 0)
				acct.Cancel(working);
			if (open.Count > 0)
				acct.Flatten(open);
		}

		private void GoalOrderEvent(OrderEventArgs e)
		{
			Account owner = e.Order.Account;
			if (IsLocked(owner) && !IsSuppressed(owner)
				&& (e.OrderState == OrderState.Accepted || e.OrderState == OrderState.Working))
			{
				Print(string.Format("{0}: {1} is {5}: cancelling new order {2} {3} {4} (lockout)", Name, owner.Name, e.Order.OrderAction, e.Order.Quantity, e.Order.Instrument.FullName, IsPassed(owner) ? "PASSED" : "DONE FOR TODAY"));
				owner.Cancel(new[] { e.Order });
				return;
			}
		}

		private void UpdateStatus(string s)
		{
			if (status == null)
				return;
			string text = s ?? (string.IsNullOrEmpty(GoalAccounts) ? "no goal accounts" : "no goal");
			if (text == lastStatus)
				return;
			lastStatus  = text;
			status.Text = text;
		}

		private void UpdateMarks(double passPrice, double capPrice)
		{
			bool changed;
			lock (goalLock)
			{
				changed  = !(double.IsNaN(markPass) && double.IsNaN(passPrice)) && markPass != passPrice;
				changed |= !(double.IsNaN(markCap) && double.IsNaN(capPrice)) && markCap != capPrice;
				markPass = passPrice;
				markCap  = capPrice;
			}
			if (changed && ChartControl != null)
				ForceRefresh();
		}

		public override void OnRenderTargetChanged()
		{
			if (dxPass != null) { dxPass.Dispose(); dxPass = null; }
			if (dxCap  != null) { dxCap.Dispose();  dxCap  = null; }
			if (RenderTarget == null)
				return;
			SolidColorBrush wpf = GoalMarkColor as SolidColorBrush;
			System.Windows.Media.Color c = wpf != null ? wpf.Color : Colors.Gold;
			dxPass = new SharpDX.Direct2D1.SolidColorBrush(RenderTarget, new SharpDX.Color4(c.R / 255f, c.G / 255f, c.B / 255f, 1f));
			dxCap  = new SharpDX.Direct2D1.SolidColorBrush(RenderTarget, new SharpDX.Color4(c.R / 255f, c.G / 255f, c.B / 255f, 0.4f));
		}

		// two dots just inside the price scale: full colour = pass goal, faded = daily cap; hollow at the edge when off screen
		protected override void OnRender(ChartControl chartControl, ChartScale chartScale)
		{
			if (!ShowGoalMarks || dxPass == null || dxCap == null || ChartPanel == null)
				return;
			double passP, capP;
			lock (goalLock)
			{
				passP = markPass;
				capP  = markCap;
			}
			float x = ChartPanel.X + ChartPanel.W - MarkSize - 3f;
			if (!double.IsNaN(capP))
				DrawMark(chartScale, x, capP, dxCap);
			if (!double.IsNaN(passP))
				DrawMark(chartScale, x, passP, dxPass);
		}

		private void DrawMark(ChartScale chartScale, float x, double price, SharpDX.Direct2D1.Brush brush)
		{
			float y   = chartScale.GetYByValue(price);
			float top = ChartPanel.Y + MarkSize + 2f, bottom = ChartPanel.Y + ChartPanel.H - MarkSize - 2f;
			bool  off = y < top || y > bottom;
			y = Math.Max(top, Math.Min(bottom, y));
			var dot = new SharpDX.Direct2D1.Ellipse(new SharpDX.Vector2(x, y), MarkSize, MarkSize);
			if (off)
				RenderTarget.DrawEllipse(dot, brush, 2f);
			else
				RenderTarget.FillEllipse(dot, brush);
		}
		#endregion

		#region Mirror / trade copier
		private List<Account> ComputeMirrorGroup()
		{
			string[] frags = Fragments(MirrorAccounts);
			if (frags.Length == 0)
				return Candidates();
			lock (Account.All)
				return Account.All.Where(a => IsUsable(a) && frags.Any(f => a.Name.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0))
					.OrderBy(a => a.Name).ToList();
		}

		// UI timer: refresh the group, hook its accounts, adopt existing orders once, run due flat checks
		private void MirrorTick()
		{
			List<Account> group = ComputeMirrorGroup();
			string key = string.Join(", ", group.Select(a => a.Name));
			if (key != lastMirrorKey)
			{
				lastMirrorKey = key;
				Print(Name + ": mirror group (" + group.Count + "): " + (key.Length == 0 ? "(none)" : AccountsWithCash(group)));
			}
			foreach (Account a in group)
				HookAccount(a);
			mirrorGroup = group;

			if (!mirrorAdopted && group.Count > 1)
			{
				mirrorAdopted = true;
				AdoptExistingMirrors(group);
			}

			List<FlatCheck> due;
			lock (mirrorLock)
			{
				due = flatChecks.Where(f => f.Due <= DateTime.Now).ToList();
				flatChecks.RemoveAll(f => f.Due <= DateTime.Now);
			}
			foreach (FlatCheck f in due)
				RunFlatCheck(f, group);
			ChaseTick();
		}

		private static bool IsMirrorCopy(Order o)
		{
			return o.Name != null && o.Name.StartsWith(MirrorTag, StringComparison.Ordinal);
		}

		private static bool SameShape(Order a, Order b)
		{
			return a.Instrument.FullName == b.Instrument.FullName && a.OrderAction == b.OrderAction && a.OrderType == b.OrderType
				&& Math.Abs(a.LimitPrice - b.LimitPrice) < 1e-9 && Math.Abs(a.StopPrice - b.StopPrice) < 1e-9;
		}

		// On (re)load: pair each working source order with working Mirror orders of the same shape on the other accounts
		private void AdoptExistingMirrors(List<Account> group)
		{
			int adopted = 0;
			lock (mirrorLock)
			{
				foreach (Account src in group)
				{
					List<Order> sources;
					lock (src.Orders)
						sources = src.Orders.Where(o => IsWorking(o) && !IsMirrorCopy(o) && o.Name != GoalTag).ToList();
					foreach (Order o in sources)
					{
						if (FindEntry(o) != null)
							continue;
						MirrorEntry entry = new MirrorEntry { Source = o, AccountName = src.Name, OrderId = o.OrderId, Exit = IsExitOrder(src, o),
							Limit = o.LimitPrice, Stop = o.StopPrice, Qty = o.Quantity };
						foreach (Account tgt in group.Where(t => t.Name != src.Name))
						{
							Order copy;
							lock (tgt.Orders)
								copy = tgt.Orders.FirstOrDefault(c => IsWorking(c) && IsMirrorCopy(c) && SameShape(c, o) && !mirrored.Any(m => m.Copies.Contains(c)));
							if (copy != null)
							{
								entry.Copies.Add(copy);
								adopted++;
							}
						}
						mirrored.Add(entry);
					}
				}
			}
			if (adopted > 0)
				Print(Name + ": adopted " + adopted + " existing Mirror order(s).");
		}

		// call under mirrorLock.  Same object, or same account + broker OrderId (NT may hand out a new Order
		// object after a change).  Keeps the entry's Source/OrderId current.
		private MirrorEntry FindEntry(Order o)
		{
			string id = o.OrderId ?? string.Empty;
			foreach (MirrorEntry m in mirrored)
			{
				if (ReferenceEquals(m.Source, o))
				{
					if (string.IsNullOrEmpty(m.OrderId) && id.Length > 0)
						m.OrderId = id;
					return m;
				}
				if (id.Length > 0 && m.OrderId == id && m.AccountName == o.Account.Name)
				{
					m.Source = o;
					return m;
				}
				// entry created before its id was known (market order): same shape within 5 s = same order
				if (string.IsNullOrEmpty(m.OrderId) && m.AccountName == o.Account.Name && (DateTime.Now - m.Created).TotalSeconds < 5
					&& m.Source.Name == o.Name && m.Source.Instrument.FullName == o.Instrument.FullName && m.Source.OrderAction == o.OrderAction
					&& m.Source.OrderType == o.OrderType && m.Source.Quantity == o.Quantity)
				{
					if (DebugLog) Print(Name + ": matched " + o.Account.Name + " order by shape (id " + id + ")");
					m.Source = o;
					m.OrderId = id;
					return m;
				}
			}
			return null;
		}

		private static bool IsExitOrder(Account acct, Order o)
		{
			Position p = PositionOf(acct, o.Instrument);
			if (p == null)
				return false;
			bool sell = o.OrderAction == OrderAction.Sell || o.OrderAction == OrderAction.SellShort;
			return p.MarketPosition == MarketPosition.Long ? sell : !sell;
		}

		// one failing target must not stop the others.  An identical Mirror order already resting on the target (left by
		// another instance or an earlier run) is adopted instead of duplicated.  Call under mirrorLock.
		private Order TrySubmitCopy(Account tgt, Order o, int qty)
		{
			try
			{
				Order existing;
				lock (tgt.Orders)
					existing = tgt.Orders.FirstOrDefault(c => IsWorking(c) && c.Name == MirrorTag && SameShape(c, o) && c.Quantity == qty
						&& !mirrored.Any(m => m.Copies.Any(x => SameOrder(x, c))));
				if (existing != null)
				{
					Print(Name + ": " + tgt.Name + " already has an identical Mirror order (another instance running? reload every chart/tab that has this indicator); adopting it instead of creating a second one.");
					return existing;
				}
				if (o.OrderType == OrderType.Market)
				{
					// a market copy of the same shape sent to this account in the last 2 s (by another instance) counts as done
					Order recent;
					lock (tgt.Orders)
						recent = tgt.Orders.FirstOrDefault(c => c.Name == MirrorTag && c.OrderType == OrderType.Market && c.OrderAction == o.OrderAction
							&& c.Instrument.FullName == o.Instrument.FullName && c.Quantity == qty && c.OrderState != OrderState.Rejected
							&& Math.Abs((DateTime.Now - c.Time).TotalSeconds) < 2 && !mirrored.Any(m => m.Copies.Any(x => SameOrder(x, c))));
					if (recent != null)
					{
						Print(Name + ": " + tgt.Name + " already received an identical Mirror market order a moment ago (another instance running? reload every chart/tab); not sending a second one.");
						return recent;
					}
				}
				return SubmitCopy(tgt, o, qty);
			}
			catch (Exception ex)
			{
				Print(Name + ": mirror to " + tgt.Name + " FAILED: " + ex.Message);
				return null;
			}
		}

		private Order SubmitCopy(Account tgt, Order o, int qty)
		{
			string oco  = string.IsNullOrEmpty(o.Oco) ? string.Empty : o.Oco + "_" + tgt.Name;
			Order  copy = tgt.CreateOrder(o.Instrument, o.OrderAction, o.OrderType, OrderEntry.Manual, o.TimeInForce, qty,
				o.LimitPrice, o.StopPrice, oco, MirrorTag, o.Gtd, null);
			tgt.Submit(new[] { copy });
			Print(string.Format("{0}: mirror {1} -> {2}: {3} {4} {5} {6}{7}{8}", Name, o.Account.Name, tgt.Name, o.OrderAction, qty,
				o.Instrument.FullName, o.OrderType, o.LimitPrice > 0 ? " limit " + o.LimitPrice : string.Empty, o.StopPrice > 0 ? " stop " + o.StopPrice : string.Empty));
			return copy;
		}

		private static string OrderKey(Order o)
		{
			return o.Account.Name + "|" + (o.OrderId ?? string.Empty);
		}

		private static bool SameOrder(Order a, Order b)
		{
			if (ReferenceEquals(a, b))
				return true;
			return !string.IsNullOrEmpty(a.OrderId) && a.OrderId == b.OrderId && a.Account.Name == b.Account.Name;
		}

		// the linked set a Mirror copy belongs to (updates the stored copy reference); call under mirrorLock
		private MirrorEntry FindEntryByCopy(Order o)
		{
			foreach (MirrorEntry m in mirrored)
				for (int i = 0; i < m.Copies.Count; i++)
					if (SameOrder(m.Copies[i], o))
					{
						if (!ReferenceEquals(m.Copies[i], o))
							m.Copies[i] = o;
						return m;
					}
			return null;
		}

		private bool ValuesDiffer(MirrorEntry m, Order o)
		{
			return Math.Abs(o.LimitPrice - m.Limit) > 1e-9 || Math.Abs(o.StopPrice - m.Stop) > 1e-9 || o.Quantity != m.Qty;
		}

		// push the agreed price/size to every working member except the one the user just moved
		private void PushValues(MirrorEntry m, Order except, string movedBy)
		{
			List<Order> members = new[] { m.Source }.Concat(m.Copies).ToList();
			foreach (Order c in members)
			{
				if (c == null || SameOrder(c, except))
					continue;
				if (c.OrderState != OrderState.Working && c.OrderState != OrderState.Accepted)
					continue;
				int qty = m.Qty;
				if (m.Exit && IsMirrorCopy(c))
				{
					Position tp = PositionOf(c.Account, c.Instrument);
					if (tp != null)
						qty = Math.Min(qty, tp.Quantity);
				}
				bool diff = Math.Abs(c.LimitPrice - m.Limit) > 1e-9 || Math.Abs(c.StopPrice - m.Stop) > 1e-9 || c.Quantity != qty;
				if (!diff)
					continue;
				c.LimitPriceChanged = m.Limit;
				c.StopPriceChanged  = m.Stop;
				c.QuantityChanged   = qty;
				pendingChange.Add(OrderKey(c));
				c.Account.Change(new[] { c });
				Print(string.Format("{0}: mirror change {1} -> {2}: {3}{4}{5}", Name, movedBy, c.Account.Name, qty,
					m.Limit > 0 ? " limit " + m.Limit : string.Empty, m.Stop > 0 ? " stop " + m.Stop : string.Empty));
			}
		}

		// any member (source or copy) filled: start the chase clock for the stragglers
		private void NoteFill(MirrorEntry m, Order o, OrderState state)
		{
			if (m.FirstFill != DateTime.MinValue)
				return;
			m.FirstFill = DateTime.Now;
			if (ChaseSeconds > 0 && DebugLog)
				Print(string.Format("{0}: first fill on {1} ({2}); unfilled members go to market in {3:0.#} s", Name, o.Account.Name, state, ChaseSeconds));
		}

		// events from Mirror copies: user moved/cancelled a copy, or a copy filled
		private void MirrorCopyEvent(OrderEventArgs e)
		{
			Order o = e.Order;
			lock (mirrorLock)
			{
				MirrorEntry m = FindEntryByCopy(o);
				if (m == null)
				{
					if (o.Name == MirrorTag && (e.OrderState == OrderState.Working || e.OrderState == OrderState.Accepted) && !string.IsNullOrEmpty(o.OrderId) && foreignWarned.Add(OrderKey(o)))
						Print(Name + ": WARNING: Mirror order on " + o.Account.Name + " (" + o.OrderAction + " " + o.Quantity + " " + o.Instrument.FullName + " limit " + o.LimitPrice + ") was not created by this engine. Another AccountCycleButton instance is mirroring, probably an older build on another chart or tab: reload every chart that has the indicator, or keep it on one chart only.");
					return;
				}
				string key = OrderKey(o);
				if (e.OrderState == OrderState.Filled || e.OrderState == OrderState.PartFilled)
				{
					pendingChange.Remove(key);
					NoteFill(m, o, e.OrderState);
					return;
				}
				if (e.OrderState == OrderState.Cancelled || e.OrderState == OrderState.Rejected)
				{
					pendingChange.Remove(key);
					if (ourCancels.Remove(key) || m.Chasing || e.OrderState == OrderState.Rejected)
						return;
					// user cancelled a copy by hand: that cancels the whole set
					Print(Name + ": " + o.Account.Name + " copy cancelled by hand; cancelling the rest of the set");
					CancelSet(m, o);
					return;
				}
				if (e.OrderState != OrderState.Working && e.OrderState != OrderState.Accepted)
					return;
				if (!ValuesDiffer(m, o))
				{
					pendingChange.Remove(key);                                // our change landed (or nothing changed)
					return;
				}
				if (pendingChange.Contains(key))
					return;                                                   // stale values from before our change
				// the user moved this copy: it becomes the agreed value for the set
				m.Limit = o.LimitPrice; m.Stop = o.StopPrice;
				if (!m.Exit) m.Qty = o.Quantity;
				PushValues(m, o, o.Account.Name);
			}
		}

		// cancel every working member of a set except the one that triggered it; call under mirrorLock
		private void CancelSet(MirrorEntry m, Order except)
		{
			mirrored.Remove(m);
			foreach (Order c in new[] { m.Source }.Concat(m.Copies).ToList())
			{
				if (c == null || SameOrder(c, except) || !IsWorking(c))
					continue;
				Print(Name + ": mirror cancel " + c.Account.Name);
				ourCancels.Add(OrderKey(c));
				c.Account.Cancel(new[] { c });
			}
			pendingExits.RemoveAll(p => p.Entry == m);
		}

		// UI timer: ChaseSeconds after the first fill in a set, every member still working is CANCELLED.  The market
		// order is sent only when the cancel is confirmed (ChaseCancelled), for whatever was still unfilled then.
		private void ChaseTick()
		{
			if (ChaseSeconds <= 0)
				return;
			lock (mirrorLock)
			{
				foreach (MirrorEntry m in mirrored.Where(m => m.FirstFill != DateTime.MinValue && !m.Chasing && (DateTime.Now - m.FirstFill).TotalSeconds >= ChaseSeconds).ToList())
				{
					m.Chasing = true;
					foreach (Order c in new[] { m.Source }.Concat(m.Copies).ToList())
					{
						if (c == null || !IsWorking(c))
							continue;
						Print(string.Format("{0}: chase: {1} still unfilled {2:0.#} s after the first fill in the set; cancelling (market follows once the cancel is confirmed)",
							Name, c.Account.Name, ChaseSeconds));
						chaseWaiting[OrderKey(c)] = DateTime.Now;
						try { c.Account.Cancel(new[] { c }); }
						catch (Exception ex) { Print(Name + ": chase cancel on " + c.Account.Name + " FAILED: " + ex.Message); chaseWaiting.Remove(OrderKey(c)); }
					}
					mirrored.Remove(m);
					pendingExits.RemoveAll(p => p.Entry == m);
				}
				// safety: a cancel that is neither confirmed nor filled within 10 s is dropped with a warning, never chased blind
				foreach (string k in chaseWaiting.Where(kv => (DateTime.Now - kv.Value).TotalSeconds > 10).Select(kv => kv.Key).ToList())
				{
					Print(Name + ": chase: no cancel confirmation for " + k + " after 10 s; NOT sending a market order, check the account by hand.");
					chaseWaiting.Remove(k);
				}
			}
		}

		// order event for an order we are chasing: Cancelled -> market for the unfilled remainder; Filled -> nothing to do
		private bool ChaseEvent(OrderEventArgs e)
		{
			Order o = e.Order;
			string key = OrderKey(o);
			lock (mirrorLock)
			{
				if (!chaseWaiting.ContainsKey(key))
					return false;
				if (e.OrderState == OrderState.Filled)
				{
					chaseWaiting.Remove(key);
					Print(Name + ": chase: " + o.Account.Name + " filled before the cancel took; nothing to send");
					return true;
				}
				if (e.OrderState != OrderState.Cancelled && e.OrderState != OrderState.Rejected)
					return true;                                              // CancelPending / CancelSubmitted / PartFilled: keep waiting
				chaseWaiting.Remove(key);
				int remaining = o.Quantity - o.Filled;
				if (remaining <= 0)
					return true;
				Print(string.Format("{0}: chase: {1} cancel confirmed, sending {2} {3} {4} at market", Name, o.Account.Name, o.OrderAction, remaining, o.Instrument.FullName));
				try
				{
					Order mkt = o.Account.CreateOrder(o.Instrument, o.OrderAction, OrderType.Market, OrderEntry.Manual, TimeInForce.Day,
						remaining, 0, 0, string.Empty, MirrorTag + "Chase", NinjaTrader.Core.Globals.MaxDate, null);
					o.Account.Submit(new[] { mkt });
				}
				catch (Exception ex)
				{
					Print(Name + ": chase market on " + o.Account.Name + " FAILED: " + ex.Message);
				}
				return true;
			}
		}

		private void MirrorOrderEvent(OrderEventArgs e)
		{
			Order o = e.Order;
			if (o.Name == GoalTag)
				return;
			if (ChaseEvent(e))
				return;
			if (IsMirrorCopy(o))
			{
				MirrorCopyEvent(e);
				return;
			}
			Account src = o.Account;
			List<Account> group = mirrorGroup;
			if (!group.Any(a => a.Name == src.Name))
			{
				if (DebugLog) Print(Name + ": not mirrored, " + src.Name + " is not in the mirror group");
				return;
			}
			if (IsSuppressed(src) || IsLocked(src))
			{
				if (DebugLog) Print(Name + ": not mirrored, " + src.Name + " is " + (IsPassed(src) ? "PASSED" : IsDayDone(src) ? "done for today (daily cap)" : "suppressed after a flatten"));
				return;
			}
			List<Account> targets = group.Where(a => a.Name != src.Name && !IsLocked(a)).ToList();

			lock (mirrorLock)
			{
				MirrorEntry entry = FindEntry(o);
				bool known = entry != null;
				bool ready = o.OrderType == OrderType.Market
					? e.OrderState != OrderState.Initialized && e.OrderState != OrderState.Rejected && e.OrderState != OrderState.Cancelled
					: (e.OrderState == OrderState.Accepted || e.OrderState == OrderState.Working) && !string.IsNullOrEmpty(o.OrderId);

				if (!known && ready)
				{
					entry = new MirrorEntry { Source = o, AccountName = src.Name, OrderId = o.OrderId, Exit = IsExitOrder(src, o),
						Limit = o.LimitPrice, Stop = o.StopPrice, Qty = o.Quantity };
					mirrored.Add(entry);
					foreach (Account tgt in targets)
					{
						int qty = o.Quantity;
						if (entry.Exit)
						{
							Position tp = PositionOf(tgt, o.Instrument);
							if (tp == null)
							{
								pendingExits.Add(new PendingExit { Account = tgt, Entry = entry });
								Print(Name + ": " + tgt.Name + " is flat in " + o.Instrument.FullName + "; exit from " + src.Name + " queued until it has a position.");
								continue;
							}
							qty = Math.Min(qty, tp.Quantity);
						}
						Order copy = TrySubmitCopy(tgt, o, qty);
						if (copy != null)
							entry.Copies.Add(copy);
					}
					if (e.OrderState == OrderState.Filled || e.OrderState == OrderState.PartFilled)
						NoteFill(entry, o, e.OrderState);
					return;
				}
				if (!known)
				{
					if (DebugLog) Print(Name + ": not mirrored yet, state " + e.OrderState + (string.IsNullOrEmpty(o.OrderId) ? ", no order id yet" : "") + " (waiting for Accepted/Working with an id)");
					return;
				}
				string key = OrderKey(o);

				if (e.OrderState == OrderState.Cancelled || e.OrderState == OrderState.Rejected)
				{
					pendingChange.Remove(key);
					if (entry.Chasing)
						return;                                               // our own cancel during a chase
					mirrored.Remove(entry);
					pendingExits.RemoveAll(p => p.Entry == entry);
					foreach (Order c in entry.Copies.Where(IsWorking).ToList())
					{
						Print(Name + ": mirror cancel " + c.Account.Name + " (" + src.Name + " order " + e.OrderState + ")");
						ourCancels.Add(OrderKey(c));
						c.Account.Cancel(new[] { c });
					}
					return;
				}
				if (e.OrderState == OrderState.Filled || e.OrderState == OrderState.PartFilled)
				{
					pendingChange.Remove(key);
					NoteFill(entry, o, e.OrderState);
					if (e.OrderState == OrderState.Filled)
						pendingExits.RemoveAll(p => p.Entry == entry);       // copies fill on their own (or get chased)
					return;
				}
				if (!ready)
					return;

				// source accepted/working: a changed value means the user moved the source
				if (!ValuesDiffer(entry, o))
				{
					pendingChange.Remove(key);
					PushValues(entry, o, src.Name);                           // catches copies that missed an earlier sync
					return;
				}
				if (pendingChange.Contains(key))
					return;                                                   // stale values from before our change
				entry.Limit = o.LimitPrice; entry.Stop = o.StopPrice;
				if (!entry.Exit) entry.Qty = o.Quantity;
				PushValues(entry, o, src.Name);
			}
		}

		private void MirrorPositionEvent(PositionEventArgs e)
		{
			Account    acct  = e.Position.Account;
			Instrument instr = e.Position.Instrument;
			if (!mirrorGroup.Any(a => a.Name == acct.Name))
				return;

			if (e.MarketPosition == MarketPosition.Flat)
			{
				if (IsSuppressed(acct) || IsLocked(acct))
					return;
				lock (mirrorLock)
					flatChecks.Add(new FlatCheck { Due = DateTime.Now.AddSeconds(2), SourceName = acct.Name, Instrument = instr });
				return;
			}

			// this account now holds a position: release exits that were waiting for it
			List<PendingExit> ready;
			lock (mirrorLock)
			{
				ready = pendingExits.Where(p => p.Account.Name == acct.Name && p.Entry.Source.Instrument.FullName == instr.FullName).ToList();
				pendingExits.RemoveAll(p => p.Account.Name == acct.Name && p.Entry.Source.Instrument.FullName == instr.FullName);
				foreach (PendingExit p in ready)
				{
					MirrorEntry entry = p.Entry;
					if (!IsWorking(entry.Source) || !mirrored.Contains(entry))
						continue;
					Order copy = TrySubmitCopy(acct, entry.Source, Math.Min(entry.Source.Quantity, e.Quantity));
					if (copy != null)
						entry.Copies.Add(copy);
				}
			}
		}

		// Two seconds after a group account went flat: the others still holding that instrument are closed with a
		// market order, and the mirrored EXIT copies that belonged to the closed source are cancelled.  Resting entry
		// orders (copies or the user's own) stay in place: only the user cancels them.
		private void RunFlatCheck(FlatCheck f, List<Account> group)
		{
			Account source = group.FirstOrDefault(x => x.Name == f.SourceName);
			if (source == null || IsLocked(source) || IsSuppressed(source))     // flat because it passed / we flattened it: others carry on
				return;
			List<Order> exitCopies;
			lock (mirrorLock)
				exitCopies = mirrored.Where(m => m.Exit && m.AccountName == f.SourceName && m.Source.Instrument.FullName == f.Instrument.FullName)
					.SelectMany(m => m.Copies).Where(IsWorking).ToList();
			foreach (Account a in group.Where(x => x.Name != f.SourceName && !IsLocked(x) && !IsSuppressed(x)))
			{
				List<Order> mine = exitCopies.Where(c => c.Account.Name == a.Name).ToList();
				if (mine.Count > 0)
				{
					Print(string.Format("{0}: {1} went flat in {2}; cancelling {3} mirrored exit order(s) on {4}", Name, f.SourceName, f.Instrument.FullName, mine.Count, a.Name));
					lock (mirrorLock)
						foreach (Order c in mine)
							ourCancels.Add(OrderKey(c));
					a.Cancel(mine);
				}
				Position p = PositionOf(a, f.Instrument);
				if (p == null)
					continue;
				Print(string.Format("{0}: {1} went flat in {2}; closing {3} {4} {5} at market", Name, f.SourceName, f.Instrument.FullName, a.Name, p.MarketPosition, p.Quantity));
				Suppress(a);
				try
				{
					Order close = a.CreateOrder(f.Instrument, p.MarketPosition == MarketPosition.Long ? OrderAction.Sell : OrderAction.BuyToCover, OrderType.Market,
						OrderEntry.Manual, TimeInForce.Day, p.Quantity, 0, 0, string.Empty, MirrorTag + "Flat", NinjaTrader.Core.Globals.MaxDate, null);
					a.Submit(new[] { close });
				}
				catch (Exception ex)
				{
					Print(Name + ": close on " + a.Name + " FAILED: " + ex.Message);
				}
			}
			lock (mirrorLock)
				pendingExits.RemoveAll(p => p.Entry.Source.Instrument.FullName == f.Instrument.FullName);
		}
		#endregion

		#region Properties
		[Display(Name = "Placement", Description = "Corner of the chart panel, or a row inside the Chart Trader panel", GroupName = "1. Button", Order = 1)]
		public AccountCycleButtonPlacement Placement { get; set; }

		[Range(6, 40)]
		[Display(Name = "Text size", GroupName = "1. Button", Order = 2)]
		public int TextSize { get; set; }

		[Range(20, 400)]
		[Display(Name = "Minimum width", GroupName = "1. Button", Order = 3)]
		public int ButtonWidth { get; set; }

		[Range(0, 200)]
		[Display(Name = "Margin X", Description = "Distance from the chart's left/right edge (chart placements only)", GroupName = "1. Button", Order = 4)]
		public int MarginX { get; set; }

		[Range(0, 200)]
		[Display(Name = "Margin Y", Description = "Distance from the chart's top/bottom edge (chart placements only)", GroupName = "1. Button", Order = 5)]
		public int MarginY { get; set; }

		[XmlIgnore]
		[Display(Name = "Background", GroupName = "1. Button", Order = 6)]
		public Brush BackColor { get; set; }

		[Browsable(false)]
		public string BackColorSerialize
		{
			get { return Serialize.BrushToString(BackColor); }
			set { BackColor = Serialize.StringToBrush(value); }
		}

		[XmlIgnore]
		[Display(Name = "Text color", GroupName = "1. Button", Order = 7)]
		public Brush TextColor { get; set; }

		[Browsable(false)]
		public string TextColorSerialize
		{
			get { return Serialize.BrushToString(TextColor); }
			set { TextColor = Serialize.StringToBrush(value); }
		}

		[Display(Name = "Hotkey Ctrl+Shift+8", Description = "Cycle the account with Ctrl+Shift+8 while this chart window is the active window", GroupName = "1. Button", Order = 8)]
		public bool UseHotkey { get; set; }

		[Display(Name = "Show button", Description = "Off = nothing is drawn; the hotkey, goal monitor and mirroring keep working (watch the Output window)", GroupName = "1. Button", Order = 0)]
		public bool ShowButton { get; set; }

		[Display(Name = "Test mode (Sim accounts)", Description = "On = the cycle list, mirror group and goal accounts are the sim accounts instead of live accounts. Also switches on by itself whenever no live account is connected (Simulated Data Feed only).", GroupName = "1. Button", Order = 11)]
		public bool TestMode { get; set; }

		[Display(Name = "Account filter", Description = "Comma-separated account names (or parts of names) to cycle through. Empty = every connected live account (Sim and Playback are skipped unless Test mode is on).", GroupName = "1. Button", Order = 9)]
		public string AccountFilter { get; set; }

		[Display(Name = "Enable eval goal", Description = "Watch the goal accounts and flatten them at market at the pass goal and at the daily consistency cap (no limit orders)", GroupName = "2. Eval goal", Order = 1)]
		public bool EnableGoal { get; set; }

		[Display(Name = "Goal accounts", Description = "Accounts to watch: names or parts of names, separated by commas. Add =value for a per-account goal, e.g. APEX123=26500, TOP55=53000 (no thousands separators). Empty = the same connected live accounts the button cycles. An account at or above its goal is PASSED and locked out (positions flattened, new orders cancelled).", GroupName = "2. Eval goal", Order = 2)]
		public string GoalAccounts { get; set; }

		[Display(Name = "Goal account value ($)", Description = "Cash + unrealized that passes the eval, used for accounts without their own =value", GroupName = "2. Eval goal", Order = 3)]
		public double GoalValue { get; set; }

		[Range(0, 100)]
		[Display(Name = "Flatten ticks past goal", Description = "Flatten the whole account at market once its value is this many ticks (of the current position size) past the goal. 0 = off", GroupName = "2. Eval goal", Order = 6)]
		public int FlattenTicks { get; set; }

		[Display(Name = "Show goal marks", Description = "Two dots at the price scale for the selected account: full colour = price that passes the eval, faded = price where today's consistency-cap flatten fires", GroupName = "2. Eval goal", Order = 7)]
		public bool ShowGoalMarks { get; set; }

		[Display(Name = "Profit target ($)", Description = "Total profit the eval requires (e.g. 1500 for a 25k eval). Used with the consistency % for the daily cap.", GroupName = "2. Eval goal", Order = 10)]
		public double ProfitTarget { get; set; }

		[Range(0, 100)]
		[Display(Name = "Consistency rule (%)", Description = "No single day may make more than this % of the profit target (50% of 1500 = $750/day). The account is flattened at market just under the cap and locked for the rest of the trading day. 0 = off.", GroupName = "2. Eval goal", Order = 11)]
		public double ConsistencyPct { get; set; }

		[Range(0, 100)]
		[Display(Name = "Day-cap flatten ticks short", Description = "The consistency-cap flatten (market, no limit order) fires when today's profit is within this many ticks (of the position) of the cap, so it never crosses it.", GroupName = "2. Eval goal", Order = 12)]
		public int DayCapTicksShort { get; set; }

		[Range(0, 23)]
		[Display(Name = "Trading day rolls at (hour)", Description = "Hour of chart time at which a new trading day begins for the daily cap (16 = 16:00 Mountain = 17:00 CT futures re-open).", GroupName = "2. Eval goal", Order = 13)]
		public int SessionRollHour { get; set; }

		[Display(Name = "Cash value includes today's closed trades", Description = "On: the broker's cash value already moves with each closed trade (usual). Off: today's realized P&L is added to the cash value. Compare the Output log with the prop firm dashboard to decide.", GroupName = "2. Eval goal", Order = 9)]
		public bool CashIncludesRealized { get; set; }

		[Range(2, 30)]
		[Display(Name = "Mark size (px)", Description = "Radius of the two dots at the price scale", GroupName = "2. Eval goal", Order = 8)]
		public int MarkSize { get; set; }

		[XmlIgnore]
		[Display(Name = "Goal mark color", GroupName = "2. Eval goal", Order = 8)]
		public Brush GoalMarkColor { get; set; }

		[Browsable(false)]
		public string GoalMarkColorSerialize
		{
			get { return Serialize.BrushToString(GoalMarkColor); }
			set { GoalMarkColor = Serialize.StringToBrush(value); }
		}

		[Display(Name = "Enable mirroring", Description = "Copy every order placed on one mirror account to all the others (limit/stop add, move, cancel; market entries; exits; flatten)", GroupName = "3. Mirror", Order = 1)]
		public bool EnableMirror { get; set; }

		[Display(Name = "Mirror accounts", Description = "Accounts that mirror each other: names or parts of names, separated by commas (Sim accounts allowed here for testing). Empty = the same connected live accounts the button cycles.", GroupName = "3. Mirror", Order = 2)]
		public string MirrorAccounts { get; set; }

		[Range(0.0, 60.0)]
		[Display(Name = "Chase after (seconds)", Description = "Once any account in a linked set is filled, members still unfilled after this many seconds are cancelled and entered at market so the set stays in sync. 0 = off.", GroupName = "3. Mirror", Order = 4)]
		public double ChaseSeconds { get; set; }

		[Display(Name = "Log order events", Description = "Print every order event, every mirror decision and each goal account's value every 30 s to the NinjaScript Output window", GroupName = "3. Mirror", Order = 3)]
		public bool DebugLog { get; set; }

		[Display(Name = "Minimum cash value ($)", Description = "Accounts whose cash value is below this are left out of the cycle and the mirror group (0 = off). Use it to drop failed eval accounts the broker still reports as connected.", GroupName = "1. Button", Order = 10)]
		public double MinCashValue { get; set; }
		#endregion
	}
}


#region NinjaScript generated code. Neither change nor remove.

namespace NinjaTrader.NinjaScript.Indicators
{
	public partial class Indicator : NinjaTrader.Gui.NinjaScript.IndicatorRenderBase
	{
		private Evan.AccountCycleButton[] cacheAccountCycleButton;
		public Evan.AccountCycleButton AccountCycleButton()
		{
			return AccountCycleButton(Input);
		}

		public Evan.AccountCycleButton AccountCycleButton(ISeries<double> input)
		{
			if (cacheAccountCycleButton != null)
				for (int idx = 0; idx < cacheAccountCycleButton.Length; idx++)
					if (cacheAccountCycleButton[idx] != null &&  cacheAccountCycleButton[idx].EqualsInput(input))
						return cacheAccountCycleButton[idx];
			return CacheIndicator<Evan.AccountCycleButton>(new Evan.AccountCycleButton(), input, ref cacheAccountCycleButton);
		}
	}
}

namespace NinjaTrader.NinjaScript.MarketAnalyzerColumns
{
	public partial class MarketAnalyzerColumn : MarketAnalyzerColumnBase
	{
		public Indicators.Evan.AccountCycleButton AccountCycleButton()
		{
			return indicator.AccountCycleButton(Input);
		}

		public Indicators.Evan.AccountCycleButton AccountCycleButton(ISeries<double> input )
		{
			return indicator.AccountCycleButton(input);
		}
	}
}

namespace NinjaTrader.NinjaScript.Strategies
{
	public partial class Strategy : NinjaTrader.Gui.NinjaScript.StrategyRenderBase
	{
		public Indicators.Evan.AccountCycleButton AccountCycleButton()
		{
			return indicator.AccountCycleButton(Input);
		}

		public Indicators.Evan.AccountCycleButton AccountCycleButton(ISeries<double> input )
		{
			return indicator.AccountCycleButton(input);
		}
	}
}

#endregion
