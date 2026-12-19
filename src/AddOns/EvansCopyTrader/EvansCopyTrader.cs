// EvansCopyTrader v0.4.16 (2026-12-10) — AddOn, window and tab
// v0.4.16: messages (cards) live ONLY under the Messages button (the trader: "i don't want to see them in the window"):
//          no banner above the grid, no stripe or tooltip on the rows. The list has Clear all; Dismiss and Clear all
//          hide at once and tell the engine on a worker thread. Blown is a plain check box that acts on the click
//          (the grid's check box needed a second click or a click elsewhere, then waited on the engine): the row
//          leaves at once; a leader or an account still holding a position or orders asks first.
// v0.3.1: the totals stand apart: a gap and a sum line above them, a solid background, "TOTAL" in the Account
//         column (firm in the Firm column, the account count in the tooltip). "Liquidate at" is a plain number;
//         only Room carries the green / amber / brown / red.
// v0.3.0: Settings has a "Risk rules" section (hard stop points, room for a second contract, done for the day after a
//         stop); "Back to full size at" is now "Full size (ES) needs room" (1,000). Turning a rule off asks first. The
//         footer shows the rules.
// v0.2.14: CANCEL ORDERS button left of FLATTEN ALL: every account's resting orders go, except an open trade's stop and
//          target; no position is closed. Asks first.
// v0.2.13: the add-on starts the engine when the Control Center opens (NinjaTrader's start, and again after every
//          compile), so it runs without the window; the window and the cards chart only show it.
// v0.2.9: wording only (the drawdown buffer is a stop again, then micros only).
// v0.2.8: wording only (micros only now converts ES to MES instead of blocking it; see CopyReplication.cs).
// v0.2.7: micros only. Settings: "Drawdown buffer" now switches an account to micros only, and a new "Back to full
//         size at" room (500). A micros-only row reads "Micro · ..." on a violet state cell; right-click the Role cell
//         for "Full size now" (refused while the room is at or under the buffer).
// v0.2.6: Settings has the early-close days and their flatten time; the firm form has the firm's early-close time,
//         "hedging counts the whole product group" and a "Locks on payout" column; right-click the Role cell of a
//         funded account to mark "Payout requested" (the drawdown locks at once); the footer shows today's flatten
//         time, early on an early-close day.
//
// Control Center > New > EvansCopyTrader opens the monitor window. The window shows what the
// engine (CopyEngine.cs) computes: one row per live account with profile, state, position, day
// P&L, room to each rule, payout numbers.
// UI phase 1 (2026-11-05): the grid is the window. Top bar = ON/OFF copy toggle, mode text, leader,
// then the bell (cards flyout), the gear menu (settings, sync, log, folder, self test) and FLATTEN ALL.
// Cards: a colored stripe on the account's row (red / amber / blue by the worst open card) with the
// cards in the row's tooltip; cards that need an answer (buttons, or sticky) are one-line banners above
// the grid; the bell opens the full list. The log is a bottom drawer (gear > Show log, or click the
// last log line in the footer).
// UI phase 2: columns modeled on the screenshots with the engine's numbers: a connection dot, Pos, Qty
// (minis-equivalent), Unrealized, Day P&L, Value, From start, Liquidate at, Room (cell colored green /
// amber / brown / red by what is left above the drawdown buffer, as a share of the rule's drawdown), DD
// (Trail / EOD / Locked). Below the accounts: one bold row per firm with its count and sums, then Total.
// The State column is folded into Reason ("Locked · drawdown").
// UI phase 3: the grid is themed dark (NinjaTrader's DataGrid default is light); small flat buttons;
// the Role cell is a button: click cycles follower -> watch -> off, right-click offers Make leader and
// the three roles (the Watch / Excl. checkboxes and the leader dropdown are gone; the top bar names the
// leader). Right-click a column header for the column chooser; visibility, widths and order are saved
// in Documents\NinjaTrader 8\EvansCopyTrader\ui.txt. First run: Firm, DD, Buffer and Payout goal start
// hidden; the Total row only shows with two or more firms. There is no "off" role: every connected account
// is leader, follower or watch, so a hand trade on any of them is seen and the rules apply.
//
// Spec: Documents\AI Project\EvansCopyTrader\SPEC.md

#region Using declarations
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml.Linq;
using NinjaTrader.Gui;
using NinjaTrader.Gui.Tools;
using NinjaTrader.NinjaScript;
#endregion

namespace NinjaTrader.NinjaScript.AddOns
{
	// ================================================================ AddOn: the Control Center menu entry
	public class EvansCopyTraderAddOn : AddOnBase
	{
		private NTMenuItem addOnMenuItem;
		private NTMenuItem existingMenuNew;
		private bool engineRef;

		protected override void OnStateChange()
		{
			if (State == State.SetDefaults)
			{
				Description = "Copy trader for prop-firm accounts: one leader, every other account follows, rules enforced. The engine runs from NinjaTrader's start, window open or not.";
				Name = "EvansCopyTrader";
			}
		}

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
			existingMenuNew = cc.FindFirst("ControlCenterMenuItemNew") as NTMenuItem;
			if (existingMenuNew == null)
				return;
			addOnMenuItem = new NTMenuItem { Header = "EvansCopyTrader", Style = Application.Current.TryFindResource("MainMenuItem") as Style };
			existingMenuNew.Items.Add(addOnMenuItem);
			addOnMenuItem.Click += OnMenuItemClick;
		}

		protected override void OnWindowDestroyed(Window window)
		{
			if (addOnMenuItem != null && window is ControlCenter)
			{
				if (existingMenuNew != null && existingMenuNew.Items.Contains(addOnMenuItem))
					existingMenuNew.Items.Remove(addOnMenuItem);
				addOnMenuItem.Click -= OnMenuItemClick;
				addOnMenuItem = null;
			}
		}

		private void OnMenuItemClick(object sender, RoutedEventArgs e)
		{
			Core.Globals.RandomDispatcher.BeginInvoke(new Action(() => new EvansCopyTraderWindow().Show()));
		}
	}

	// ================================================================ window
	public class EvansCopyTraderWindow : NTWindow, IWorkspacePersistence
	{
		public EvansCopyTraderWindow()
		{
			Caption = "EvansCopyTrader";
			Width = 1400;
			Height = 820;

			TabControl tc = new TabControl();
			TabControlManager.SetIsMovable(tc, true);
			TabControlManager.SetCanAddTabs(tc, false);
			TabControlManager.SetCanRemoveTabs(tc, true);
			TabControlManager.SetFactory(tc, new EvansCopyTraderTabFactory());
			Content = tc;
			tc.AddNTTabPage(new EvansCopyTraderTab());

			Loaded += (o, e) =>
			{
				if (WorkspaceOptions == null)
					WorkspaceOptions = new WorkspaceOptions("EvansCopyTrader-" + Guid.NewGuid().ToString("N"), this);
			};
		}

		public void Restore(XDocument document, XElement element)
		{
			if (element == null) return;
			if (MainTabControl != null) MainTabControl.RestoreFromXElement(element);
		}

		public void Save(XDocument document, XElement element)
		{
			if (element == null) return;
			if (MainTabControl != null) MainTabControl.SaveToXElement(element);
		}

		public WorkspaceOptions WorkspaceOptions { get; set; }
	}

	public class EvansCopyTraderTabFactory : INTTabFactory
	{
		public NTWindow CreateParentWindow() { return new EvansCopyTraderWindow(); }
		public NTTabPage CreateTabPage(string typeName, bool isTrue) { return new EvansCopyTraderTab(); }
	}

	// ================================================================ settings dialog
	public class EvansCopyTraderSettingsWindow : Window
	{
		private readonly TextBox buffer, microBack, warn, flatten, filter, chase, blownBox, earlyDays, earlyTime;
		private readonly TextBox hardStop, secondRoom;		// v0.3.0 risk rules
		private readonly TextBox dailyLoss, floorArm;		// v0.4.0
		private readonly CheckBox shadow, testMode, stopDay, allDone;
		private readonly StackPanel firmList;

		private void FillFirms()
		{
			firmList.Children.Clear();
			foreach (FirmDef f in CopyEngine.Firms().OrderBy(x => x.Name))
			{
				FirmDef def = f;
				var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
				var edit = new Button { Content = "Edit", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 6, 0) };
				edit.Click += (o, e) => { if (new FirmSetupWindow(def.Clone()) { Owner = this }.ShowDialog() == true) FillFirms(); };
				var del = new Button { Content = "Delete", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 10, 0) };
				del.Click += (o, e) =>
				{
					if (MessageBox.Show("Delete " + def.Name + "? Its accounts go back to 'unknown firm' (still copied, no rules).", "EvansCopyTrader", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
					{ CopyEngine.DeleteFirm(def.Id); FillFirms(); }
				};
				DockPanel.SetDock(edit, Dock.Right); DockPanel.SetDock(del, Dock.Right);
				row.Children.Add(del); row.Children.Add(edit);
				string what = (def.Brokerage ? "brokerage" + (def.Floor > 0 ? ", floor " + def.Floor.ToString("N0") : ", no rules") : def.Rules.Count + " rule row(s)") + (def.FlattenTime.HasValue ? ", closes " + def.FlattenTime.Value.ToString(@"hh\:mm") : "")
					+ (def.EarlyFlattenTime.HasValue ? ", early close " + def.EarlyFlattenTime.Value.ToString(@"hh\:mm") : "") + (def.Brokerage ? "" : def.HedgeGroups ? ", hedging: product group" : ", hedging: same product");
				row.Children.Add(new TextBlock { Text = def.Name + "  (" + def.Prefixes + ")  " + what, Foreground = Brushes.Gainsboro, VerticalAlignment = VerticalAlignment.Center });
				firmList.Children.Add(row);
			}
			if (firmList.Children.Count == 0) firmList.Children.Add(new TextBlock { Text = "None yet.", Foreground = Brushes.DarkGray });
		}

		public EvansCopyTraderSettingsWindow()
		{
			Title = "EvansCopyTrader settings";
			Width = 760; Height = 560;
			WindowStartupLocation = WindowStartupLocation.CenterOwner;
			Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1D, 0x22));
			Foreground = Brushes.Gainsboro;

			var root = new StackPanel { Margin = new Thickness(16) };
			root.Children.Add(new TextBlock { Text = "Engine settings (apply to every account)", FontWeight = FontWeights.Bold, FontSize = 14, Foreground = Brushes.Gainsboro, Margin = new Thickness(0, 0, 0, 8) });

			var form = new Grid();
			form.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });
			form.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
			form.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
			buffer = Row(form, 0, "Drawdown buffer: micros only at ($)", CopyEngine.DrawdownBuffer.ToString(CultureInfo.InvariantCulture), "A stop: at this much room above the firm's liquidation level the account is closed and from then on trades micros only (its ES orders become MES; a follower sits out the rest of the trade and gets its copies in MES; a leader's followers keep their size). No stop after this.");
			microBack = Row(form, 1, "Full size (ES) needs room ($)", CopyEngine.RiskShown("microBackRoom").ToString(CultureInfo.InvariantCulture), "Your room rule: under this much room a flat account trades MES only (one full ES hard stop costs about $768, so this keeps one trade from ending the account). Back to ES by itself once flat with this much. Must be more than the buffer.");
			warn = Row(form, 2, "Warn within ($)", CopyEngine.WarnDollars.ToString(CultureInfo.InvariantCulture), "Warning card when this close to the drawdown buffer, the target or the daily cap.");
			flatten = Row(form, 3, "Flatten time (HH:mm, chart time)", CopyEngine.FlattenTime.ToString(@"hh\:mm"), "Every account is flattened here. Take Profit closes at 14:55 Mountain; 14:53 leaves a margin.");
			filter = Row(form, 4, "Account filter (name fragments, comma)", CopyEngine.AccountFilter, "Empty = every connected account. Example: TAKEPROFIT");
			chase = Row(form, 5, "Chase after (seconds)", CopyEngine.ChaseSeconds.ToString(CultureInfo.InvariantCulture), "When the leader fills a resting order and a copy has not, the copy is cancelled and sent to market after this many seconds. 0 = never chase.");
			blownBox = Row(form, 6, "Blown accounts (names, comma)", CopyEngine.BlownList, "Accounts the firm blew: off the dashboard and never touched until each connects with a fresh start balance, which drops it from this list by itself. Add a name to flag an account that is not on the dashboard; remove one to bring it back now.");
			earlyDays = Row(form, 7, "Early-close days (dates, comma)", CopyEngine.EarlyCloseDaysText, "The market's half days, like 2026-11-27. On these days every account flattens at the early time below, or at its firm's own early time. Add next year's from your firm's notice (Tradeify posts them in Discord).");
			earlyTime = Row(form, 8, "Early-close flatten (HH:mm, chart time)", CopyEngine.EarlyFlattenTime.ToString(@"hh\:mm"), "Flatten time on early-close days for firms without their own. CME index futures stop at 11:00-11:15 Mountain on those days.");
			root.Children.Add(form);

			// v0.3.0: the trader's own risk rules (2026-11-17 study of their trades)
			root.Children.Add(new TextBlock { Text = "Risk rules (from your own trades, 2026-11-17)", FontWeight = FontWeights.Bold, FontSize = 14, Foreground = Brushes.Gainsboro, Margin = new Thickness(0, 18, 0, 6) });
			var risk = new Grid();
			risk.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });
			risk.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
			risk.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
			hardStop = Row(risk, 0, "Hard stop (ES points)", CopyEngine.RiskShown("hardStopPoints").ToString(CultureInfo.InvariantCulture), "Every open position gets a stop this far from its average entry (other products: the same dollars per contract). It only moves closer: dragged away it comes back, cancelled it is placed again, and if the price gets past it the trade is closed at market. 0 = off.");
			secondRoom = Row(risk, 1, "Second contract needs room ($)", CopyEngine.RiskShown("secondContractRoom").ToString(CultureInfo.InvariantCulture), "1 contract at most; 2 only with this much room. Orders that would go past the limit are cancelled, and contracts that fill past it are closed at market.");
			dailyLoss = Row(risk, 2, "Daily loss limit ($)", CopyEngine.RiskShown("dailyLossLimit").ToString(CultureInfo.InvariantCulture), "Down this much today on an account (the open trade counts) = closed and done for the day. Its stop moves up to that price when it is closer than the hard stop. 0 = off.");
			floorArm = Row(risk, 3, "Start-balance floor once up ($)", CopyEngine.RiskShown("floorArm").ToString(CultureInfo.InvariantCulture), "Once an account is worth its start balance + this (an open trade counts), the start balance is its floor: reaching it closes everything and ends the day. After it stops you it is off until you are up this much again. 0 = off.");
			root.Children.Add(risk);
			stopDay = new CheckBox { Content = "Done for the day after a stop-out (the hard stop, or the drawdown buffer): the account is locked until the day rolls. The lock can't be cleared by hand.", IsChecked = CopyEngine.RiskShown("stopDayAfterStop") != 0, Foreground = Brushes.Gainsboro, Margin = new Thickness(0, 4, 0, 4) };
			root.Children.Add(stopDay);
			allDone = new CheckBox { Content = "One done = all done, per prop firm: when an account is done for the day (a stop-out, the daily loss limit or the floor), every account at the same firm is locked until the day rolls. Other firms keep trading under their own rules.", IsChecked = CopyEngine.RiskShown("allDone") != 0, Foreground = Brushes.Gainsboro, Margin = new Thickness(0, 4, 0, 4) };
			root.Children.Add(allDone);
			string waiting = CopyEngine.PendingRiskText;
			root.Children.Add(new TextBlock { Text = "Looser settings start the next trading day (after the " + CopyEngine.DayRollHour + ":00 roll); tighter ones at once." + (waiting.Length > 0 ? " Waiting for tomorrow: " + waiting + "." : ""), Foreground = waiting.Length > 0 ? Brushes.Gold : Brushes.DarkGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
			root.Children.Add(new TextBlock { Text = "Always on: never add to a losing trade. An order that adds at a worse price than your average entry is cancelled (Buy Mkt / Sell Mkt on a chart with MicroTradeFlags is never sent), and contracts it fills anyway are closed at market.", Foreground = Brushes.DarkGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });

			root.Children.Add(new TextBlock { Text = "Copying", FontWeight = FontWeights.Bold, FontSize = 14, Foreground = Brushes.Gainsboro, Margin = new Thickness(0, 18, 0, 6) });
			shadow = new CheckBox { Content = "Shadow mode: run everything but send NO orders (log what would have been sent)", IsChecked = CopyEngine.ShadowMode, Foreground = Brushes.Gainsboro, Margin = new Thickness(0, 4, 0, 4) };
			testMode = new CheckBox { Content = "Test mode: the roster is Sim accounts only (Sim101 leader, Sim201 / Sim301 followers). Live accounts are ignored.", IsChecked = CopyEngine.TestMode, Foreground = Brushes.Gainsboro, Margin = new Thickness(0, 4, 0, 4) };
			root.Children.Add(shadow);
			root.Children.Add(testMode);
			root.Children.Add(new TextBlock { Text = "Turning shadow mode off with test mode off sends real orders to live accounts. Every order is flagged manual. Flatten time, drawdown, target and cap rules also act for real once shadow mode is off.", Foreground = Brushes.DarkGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });

			root.Children.Add(new TextBlock { Text = "Take Profit Trader rule table (from the help center, 2026-11-01)", FontWeight = FontWeights.Bold, FontSize = 14, Foreground = Brushes.Gainsboro, Margin = new Thickness(0, 18, 0, 6) });
			var table = new Grid();
			string[] heads = { "Size", "Test target", "Max drawdown", "Contracts (mini/micro)", "Consistency", "PRO payout buffer", "News rule" };
			for (int c = 0; c < heads.Length; c++)
			{
				table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
				Cell(table, 0, c, heads[c], true);
			}
			for (int s = 1; s <= 5; s++)
			{
				RuleProfile t = RuleProfile.For(ProfileKind.Test, (AccountSize)s);
				RuleProfile p = RuleProfile.For(ProfileKind.PRO, (AccountSize)s);
				Cell(table, s, 0, CopyEngine.SizeLabel((AccountSize)s), true);
				Cell(table, s, 1, t.ProfitTarget.ToString("N0"), false);
				Cell(table, s, 2, t.MaxDrawdown.ToString("N0") + " (Test: end of day, PRO: intraday)", false);
				Cell(table, s, 3, t.MaxMinis + " / " + (t.MaxMinis * 10), false);
				Cell(table, s, 4, "Test: best day < 50% of profit. PRO: none", false);
				Cell(table, s, 5, p.PayoutBuffer.ToString("N0"), false);
				Cell(table, s, 6, "PRO: flat 1 min around FOMC, NFP, CPI", false);
			}
			root.Children.Add(table);
			root.Children.Add(new TextBlock { Text = "Day rolls at 16:00 chart time (6 PM Eastern). PRO payout split 80%, PRO+ 90%. Withdrawals of $250 or less pay a $50 fee. These numbers are built in.", Foreground = Brushes.DarkGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });

			root.Children.Add(new TextBlock { Text = "Other firms and brokerage accounts", FontWeight = FontWeights.Bold, FontSize = 14, Foreground = Brushes.Gainsboro, Margin = new Thickness(0, 18, 0, 6) });
			root.Children.Add(new TextBlock { Text = "An account is matched to a firm by the start of its name. A brokerage account (your own live account) is copied with no rules.", Foreground = Brushes.DarkGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
			firmList = new StackPanel();
			root.Children.Add(firmList);
			var addFirm = new Button { Content = "Add firm", Padding = new Thickness(12, 3, 12, 3), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
			addFirm.Click += (o, e) => { if (new FirmSetupWindow(new FirmDef()) { Owner = this }.ShowDialog() == true) FillFirms(); };
			root.Children.Add(addFirm);
			FillFirms();

			var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
			var save = new Button { Content = "Save", Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(0, 0, 8, 0) };
			save.Click += (o, e) => { if (Apply()) Close(); };
			var cancel = new Button { Content = "Cancel", Padding = new Thickness(14, 4, 14, 4) };
			cancel.Click += (o, e) => Close();
			buttons.Children.Add(save);
			buttons.Children.Add(cancel);
			root.Children.Add(buttons);
			Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
		}

		private static TextBox Row(Grid g, int r, string label, string value, string help)
		{
			g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
			var l = new TextBlock { Text = label, Foreground = Brushes.Gainsboro, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 8, 4) };
			var t = new TextBox { Text = value, Margin = new Thickness(0, 4, 8, 4) };
			var h = new TextBlock { Text = help, Foreground = Brushes.DarkGray, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 0, 4) };
			Grid.SetRow(l, r); Grid.SetColumn(l, 0);
			Grid.SetRow(t, r); Grid.SetColumn(t, 1);
			Grid.SetRow(h, r); Grid.SetColumn(h, 2);
			g.Children.Add(l); g.Children.Add(t); g.Children.Add(h);
			return t;
		}

		/// <summary>The same account names, in any order or spacing.</summary>
		private static bool SameNames(string a, string b)
		{
			Func<string, HashSet<string>> set = s => new HashSet<string>((s ?? "").Split(',', ';', '\n').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);
			return set(a).SetEquals(set(b));
		}

		private static void Cell(Grid g, int r, int c, string text, bool bold)
		{
			while (g.RowDefinitions.Count <= r) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
			var tb = new TextBlock { Text = text, Foreground = Brushes.Gainsboro, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 10, 2), FontSize = 11 };
			Grid.SetRow(tb, r); Grid.SetColumn(tb, c);
			g.Children.Add(tb);
		}

		private bool Apply()
		{
			double b, w; TimeSpan f;
			if (!double.TryParse(buffer.Text.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out b) || b < 0) { MessageBox.Show("Drawdown buffer must be a number of dollars."); return false; }
			double mb;
			if (!double.TryParse(microBack.Text.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out mb) || mb <= b) { MessageBox.Show("Back to full size must be a number of dollars, more than the drawdown buffer."); return false; }
			if (!double.TryParse(warn.Text.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out w) || w < 0) { MessageBox.Show("Warn within must be a number of dollars."); return false; }
			if (!TimeSpan.TryParseExact(flatten.Text.Trim(), new[] { @"h\:mm", @"hh\:mm" }, CultureInfo.InvariantCulture, out f)) { MessageBox.Show("Flatten time must look like 14:53."); return false; }
			double c;
			if (!double.TryParse(chase.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out c) || c < 0) { MessageBox.Show("Chase must be a number of seconds (0 = never)."); return false; }
			TimeSpan et;
			if (!TimeSpan.TryParseExact(earlyTime.Text.Trim(), new[] { @"h\:mm", @"hh\:mm" }, CultureInfo.InvariantCulture, out et)) { MessageBox.Show("Early-close flatten must look like 10:55."); return false; }
			// v0.3.0 risk rules: turning one off (or looser) asks first, it is the trader's own rule. v0.4.0: and it waits for
			// the next trading day (the engine keeps today's value); compared with what the boxes showed, so a value already
			// waiting does not ask again.
			double hsPts, sr, dl, fa;
			if (!double.TryParse(hardStop.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out hsPts) || hsPts < 0) { MessageBox.Show("Hard stop must be a number of ES points (0 = off)."); return false; }
			if (!double.TryParse(secondRoom.Text.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out sr) || sr < mb) { MessageBox.Show("Second contract needs room must be a number of dollars, at least the full-size room."); return false; }
			if (!double.TryParse(dailyLoss.Text.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out dl) || dl < 0) { MessageBox.Show("Daily loss limit must be a number of dollars (0 = off)."); return false; }
			if (!double.TryParse(floorArm.Text.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out fa) || fa < 0) { MessageBox.Show("Start-balance floor must be a number of dollars (0 = off)."); return false; }
			bool sd = stopDay.IsChecked == true, ad = allDone.IsChecked == true;
			double shownHs = CopyEngine.RiskShown("hardStopPoints"), shownMb = CopyEngine.RiskShown("microBackRoom"), shownSr = CopyEngine.RiskShown("secondContractRoom");
			double shownDl = CopyEngine.RiskShown("dailyLossLimit"), shownFa = CopyEngine.RiskShown("floorArm");
			var looser = new List<string>();
			if (hsPts <= 0 && shownHs > 0) looser.Add("the hard stop is OFF");
			else if (shownHs > 0 && hsPts > shownHs) looser.Add("the hard stop goes from " + shownHs + " to " + hsPts + " points");
			if (mb < shownMb) looser.Add("ES needs only " + mb.ToString("N0") + " of room instead of " + shownMb.ToString("N0"));
			if (sr < shownSr) looser.Add("a second contract needs only " + sr.ToString("N0") + " of room instead of " + shownSr.ToString("N0"));
			if (!sd && CopyEngine.RiskShown("stopDayAfterStop") != 0) looser.Add("you can keep trading after a stop-out");
			if (dl <= 0 && shownDl > 0) looser.Add("no daily loss limit");
			else if (shownDl > 0 && dl > shownDl) looser.Add("the daily loss limit goes from " + shownDl.ToString("N0") + " to " + dl.ToString("N0"));
			if (fa <= 0 && shownFa > 0) looser.Add("no start-balance floor");
			else if (shownFa > 0 && fa > shownFa) looser.Add("the start-balance floor waits until you are up " + fa.ToString("N0") + " instead of " + shownFa.ToString("N0"));
			if (!ad && CopyEngine.RiskShown("allDone") != 0) looser.Add("one account done no longer stops the others");
			if (looser.Count > 0 && MessageBox.Show("These are your own risk rules, set from your trades. With this change:\n\n- " + string.Join("\n- ", looser)
				+ "\n\nLooser rules start the next trading day (after the " + CopyEngine.DayRollHour + ":00 roll), not today. One trade held too long, or one more trade after a bad one, is what ended accounts before. Save anyway?",
				"EvansCopyTrader risk rules", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return false;
			// v0.4.0: a much tighter number applies at once and can't be undone until tomorrow (a typo like 75 for 750, or 1.5 for 15)
			var drastic = new List<string>();
			if (hsPts > 0 && shownHs > 0 && hsPts < shownHs / 2) drastic.Add("hard stop " + hsPts + " points (it was " + shownHs + ")");
			if (dl > 0 && shownDl > 0 && dl < shownDl / 2) drastic.Add("daily loss limit " + dl.ToString("N0") + " (it was " + shownDl.ToString("N0") + ")");
			if (mb > shownMb * 2) drastic.Add("ES needs " + mb.ToString("N0") + " of room (it was " + shownMb.ToString("N0") + ")");
			string past = dl > 0 && (shownDl <= 0 || dl < shownDl) ? CopyEngine.AccountsPastLossLimit(dl) : "";
			if ((drastic.Count > 0 || past.Length > 0) && MessageBox.Show("Tighter rules apply right now and can't be loosened again until tomorrow."
				+ (drastic.Count > 0 ? "\n\n- " + string.Join("\n- ", drastic) : "")
				+ (past.Length > 0 ? "\n\nAlready down that much today, so closed and done for the day at once" + (allDone.IsChecked == true ? " (and with one done = all done, every account at the same firm)" : "") + ": " + past : "")
				+ "\n\nSave anyway?", "EvansCopyTrader risk rules", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return false;
			bool sh = shadow.IsChecked == true, tm = testMode.IsChecked == true;
			// v0.4.0 rule 9: shadow and test mode switch the rules off for live accounts, so not while an account is done for the
			// day; neither can the account filter or the blown list drop an account out of the engine then
			bool done = CopyEngine.DoneToday;
			if (done && ((sh && !CopyEngine.ShadowMode) || (tm && !CopyEngine.TestMode)))
			{
				MessageBox.Show("Not today: an account is done for the day, and shadow or test mode would switch your risk rules off. Change it after the day rolls at " + CopyEngine.DayRollHour + ":00.", "EvansCopyTrader risk rules", MessageBoxButton.OK, MessageBoxImage.Information);
				return false;
			}
			if (done && (!string.Equals(filter.Text.Trim(), (CopyEngine.AccountFilter ?? "").Trim(), StringComparison.OrdinalIgnoreCase) || !SameNames(blownBox.Text, CopyEngine.BlownList)))
			{
				MessageBox.Show("Not today: an account is done for the day, and the account filter or the blown list would take accounts out of your risk rules. Change them after the day rolls at " + CopyEngine.DayRollHour + ":00.", "EvansCopyTrader risk rules", MessageBoxButton.OK, MessageBoxImage.Information);
				return false;
			}
			if (!sh && !tm && CopyEngine.ShadowMode)
			{
				if (MessageBox.Show("Shadow mode OFF with test mode OFF means real orders on live accounts.\n\nGo live?", "EvansCopyTrader", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return false;
			}
			string earlyErr = CopyEngine.SetEarlyClose(earlyDays.Text, et);
			if (earlyErr.Length > 0) { MessageBox.Show("Early-close days: " + earlyErr); return false; }
			CopyEngine.UpdateSettings(b, w, f, filter.Text);
			string waits = CopyEngine.UpdateRiskSettings(hsPts, mb, sr, sd, dl, fa, ad);
			if (waits.Length > 0)
				MessageBox.Show("Saved. These start the next trading day (after the " + CopyEngine.DayRollHour + ":00 roll); today keeps the rules in force:\n\n- " + waits.Replace("\n", "\n- "), "EvansCopyTrader risk rules", MessageBoxButton.OK, MessageBoxImage.Information);
			CopyEngine.SetBlownList(blownBox.Text);
			CopyEngine.UpdateCopySettings(sh, tm, c);
			return true;
		}
	}

	// ================================================================ firm setup form
	/// <summary>One editable row of a firm's table; the DataGrid binds to these.</summary>
	public class FirmRuleRow
	{
		public string Type { get; set; }
		public string Size { get; set; }
		public string Start { get; set; }
		public string Target { get; set; }
		public string Drawdown { get; set; }
		public bool Intraday { get; set; }
		public bool StopsAtStart { get; set; }
		public string ConsistencyPct { get; set; }
		public string MaxMinis { get; set; }
		public bool News { get; set; }
		public string PayoutSplitPct { get; set; }
		public string PayoutBuffer { get; set; }
		public string LockAbove { get; set; }
		public string PayoutPct { get; set; }
		public string PayoutCap { get; set; }
		public bool LocksOnPayout { get; set; }
		public string PayoutMin { get; set; }
		public string WinDays { get; set; }
		public string WinDayMin { get; set; }
		public string CycleMult { get; set; }
		public bool CyclePositive { get; set; }

		public FirmRuleRow() { Type = ""; Size = ""; Start = ""; Target = ""; Drawdown = ""; StopsAtStart = true; ConsistencyPct = ""; MaxMinis = ""; PayoutSplitPct = ""; PayoutBuffer = ""; LockAbove = ""; PayoutPct = ""; PayoutCap = ""; PayoutMin = ""; WinDays = ""; WinDayMin = ""; CycleMult = ""; }

		public static FirmRuleRow From(FirmRule r)
		{
			return new FirmRuleRow
			{
				Type = r.Type, Size = r.SizeLabel, Start = N(r.StartBalance), Target = N(r.ProfitTarget), Drawdown = N(r.MaxDrawdown), Intraday = r.DrawdownIntraday,
				StopsAtStart = r.DrawdownStopsAtStart, ConsistencyPct = r.ConsistencyPct > 0 ? N(r.ConsistencyPct * 100) : "", MaxMinis = r.MaxMinis > 0 ? r.MaxMinis.ToString() : "",
				News = r.NewsRestricted, PayoutSplitPct = r.PayoutSplit > 0 ? N(r.PayoutSplit * 100) : "", PayoutBuffer = N(r.PayoutBuffer),
				LockAbove = N(r.DrawdownLockAbove), PayoutPct = r.PayoutPct > 0 ? N(r.PayoutPct * 100) : "", PayoutCap = N(r.PayoutCap), LocksOnPayout = r.DrawdownLocksOnPayout,
				PayoutMin = N(r.PayoutMin), WinDays = r.PayoutWinDays > 0 ? r.PayoutWinDays.ToString(CultureInfo.InvariantCulture) : "", WinDayMin = N(r.PayoutWinDayMin),
				CycleMult = N(r.PayoutCycleMult), CyclePositive = r.PayoutCyclePositive
			};
		}

		public FirmRule To()
		{
			int minis, winDays;
			return new FirmRule
			{
				Type = (Type ?? "").Trim(), SizeLabel = (Size ?? "").Trim(), StartBalance = D(Start), ProfitTarget = D(Target), MaxDrawdown = D(Drawdown), DrawdownIntraday = Intraday,
				DrawdownStopsAtStart = StopsAtStart, ConsistencyPct = D(ConsistencyPct) / 100.0, MaxMinis = int.TryParse((MaxMinis ?? "").Trim(), out minis) ? minis : 0,
				NewsRestricted = News, PayoutSplit = D(PayoutSplitPct) / 100.0, PayoutBuffer = D(PayoutBuffer),
				DrawdownLockAbove = D(LockAbove), PayoutPct = D(PayoutPct) / 100.0, PayoutCap = D(PayoutCap), DrawdownLocksOnPayout = LocksOnPayout,
				PayoutMin = D(PayoutMin), PayoutWinDays = int.TryParse((WinDays ?? "").Trim(), out winDays) ? winDays : 0, PayoutWinDayMin = D(WinDayMin),
				PayoutCycleMult = D(CycleMult), PayoutCyclePositive = CyclePositive
			};
		}

		private static string N(double v) { return v == 0 ? "" : v.ToString("0.##", CultureInfo.InvariantCulture); }
		private static double D(string s) { double v; return double.TryParse((s ?? "").Replace(",", "").Replace("$", "").Replace("%", "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }
	}

	/// <summary>The questionnaire for a firm the engine does not know. Empty by default; Save writes firms.txt and re-matches every account.</summary>
	public class FirmSetupWindow : Window
	{
		private readonly FirmDef def;
		private readonly TextBox name, prefixes, flatten, floor, earlyFlatten;
		private readonly CheckBox brokerage, hedgeGroups;
		private readonly DataGrid rowsGrid;
		private readonly ObservableCollection<FirmRuleRow> rows = new ObservableCollection<FirmRuleRow>();

		public FirmSetupWindow(FirmDef def)
		{
			this.def = def;
			Title = def.Name.Length > 0 ? "Firm: " + def.Name : "New firm";
			Width = 1300; Height = 680;
			WindowStartupLocation = WindowStartupLocation.CenterOwner;
			Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1D, 0x22));
			Foreground = Brushes.Gainsboro;

			var root = new DockPanel { Margin = new Thickness(16) };
			var top = new Grid();
			top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
			top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });
			top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
			name = Field(top, 0, "Firm name", def.Name, "How it shows in the Firm column. Example: Apex, Topstep, or 'My broker'.");
			prefixes = Field(top, 1, "Account name starts with", def.Prefixes, "Comma list. An account whose name starts with one of these belongs to this firm. Example: APEX, PA-APEX");
			flatten = Field(top, 2, "Firm's close time (HH:mm, chart time)", def.FlattenTime.HasValue ? def.FlattenTime.Value.ToString(@"hh\:mm") : "", "Empty = the engine's flatten time from Settings. Fill it when this firm closes positions earlier or later than Take Profit.");
			floor = Field(top, 3, "Floor balance (brokerage only)", def.Floor > 0 ? def.Floor.ToString("0.##", CultureInfo.InvariantCulture) : "", "Close everything and lock the account when its value (cash plus open P&L) falls to this. 'Warn within' from Settings applies above it. Empty = no floor.");
			earlyFlatten = Field(top, 4, "Firm's early-close time (HH:mm, chart time)", def.EarlyFlattenTime.HasValue ? def.EarlyFlattenTime.Value.ToString(@"hh\:mm") : "", "Flatten time on the early-close days listed in Settings (the market's half days). Empty = the early-close flatten from Settings. Tradeify: flat by 12:59 PM ET, so 10:57.");
			DockPanel.SetDock(top, Dock.Top);
			root.Children.Add(top);

			brokerage = new CheckBox { Content = "Brokerage account: no prop-firm rules at all (copied, never locked)", IsChecked = def.Brokerage, Foreground = Brushes.Gainsboro, Margin = new Thickness(0, 8, 0, 4) };
			DockPanel.SetDock(brokerage, Dock.Top);
			root.Children.Add(brokerage);
			hedgeGroups = new CheckBox
			{
				Content = "Hedging counts the whole product group: long ES on one account and short NQ (or YM, RTY...) on another is a hedge. Unticked: only the same product counts (ES with MES)",
				IsChecked = def.HedgeGroups, Foreground = Brushes.Gainsboro, Margin = new Thickness(0, 4, 0, 8),
				ToolTip = "Groups: equity index (VIX counts the other way), energy, metals, currencies, interest rates, grains, livestock, crypto. Copies that would hedge are refused; hand trades that do raise a red card. Take Profit is always 'same product'."
			};
			DockPanel.SetDock(hedgeGroups, Dock.Top);
			root.Children.Add(hedgeGroups);

			var help = new TextBlock
			{
				Text = "Rule rows: one per account type and size, from the firm's help pages. Leave what the firm does not have empty (no target, no consistency rule, no cap, no payouts). "
					+ "Drawdown: the trailing amount; intraday counts open P&L, otherwise it trails end of day; 'stops at start' means the minimum balance never rises above the starting balance. "
					+ "Consistency: the biggest share of profit one day may be, in percent. Payout split: the trader's share in percent; buffer: the balance to reach before a payout.",
				Foreground = Brushes.DarkGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6)
			};
			DockPanel.SetDock(help, Dock.Top);
			root.Children.Add(help);

			var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
			var addRow = new Button { Content = "Add row", Padding = new Thickness(12, 3, 12, 3), Margin = new Thickness(0, 0, 8, 0) };
			addRow.Click += (o, e) => rows.Add(new FirmRuleRow());
			var delRow = new Button { Content = "Remove row", Padding = new Thickness(12, 3, 12, 3), Margin = new Thickness(0, 0, 24, 0) };
			delRow.Click += (o, e) => { var r = rowsGrid.SelectedItem as FirmRuleRow; if (r != null) rows.Remove(r); };
			var save = new Button { Content = "Save", Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(0, 0, 8, 0) };
			save.Click += (o, e) => { if (Apply()) { DialogResult = true; Close(); } };
			var cancel = new Button { Content = "Cancel", Padding = new Thickness(14, 4, 14, 4), IsCancel = true };
			buttons.Children.Add(addRow); buttons.Children.Add(delRow); buttons.Children.Add(save); buttons.Children.Add(cancel);
			DockPanel.SetDock(buttons, Dock.Bottom);
			root.Children.Add(buttons);

			rowsGrid = new DataGrid { AutoGenerateColumns = false, CanUserAddRows = false, ItemsSource = rows, FontSize = 12, RowHeight = 26, HeadersVisibility = DataGridHeadersVisibility.Column };
			Col("Type", "Type", 90, "Eval, Funded, Express... the firm's name for the account type");
			Col("Size", "Size", 60, "50K, 100K... shown in the Rules dropdown");
			Col("Start balance", "Start", 95, "The balance the account starts with. Used to recognize the account from its cash. 0 for accounts that start at zero");
			Col("Target", "Target", 80, "Profit target to pass; empty = none");
			Col("Max drawdown", "Drawdown", 95, "Trailing drawdown amount");
			Chk("Intraday DD", "Intraday", 85, "Ticked: the drawdown trails intraday including open P&L. Unticked: end of day");
			Chk("Stops at start", "StopsAtStart", 90, "The minimum balance stops rising once it reaches the starting balance (plus 'Lock above')");
			Col("Lock above", "LockAbove", 75, "With 'Stops at start': the minimum stops this many dollars above the start balance (Tradeify funded: 100). Empty = 0");
			Col("Consistency %", "ConsistencyPct", 95, "Largest share of total profit one day may be, in percent (Take Profit: 49, Tradeify Select eval: 40). Empty = no rule");
			Col("Max minis", "MaxMinis", 75, "Contract cap in minis (micros count a tenth). Empty = none");
			Chk("News", "News", 55, "Flat around FOMC, NFP and CPI");
			Col("Payout split %", "PayoutSplitPct", 95, "Trader's share of a payout. Empty = no payouts on this account type");
			Col("Payout buffer", "PayoutBuffer", 95, "Balance to reach before the first payout. Empty = none");
			Col("Payout %", "PayoutPct", 70, "Share of the profit one payout may take, in percent (Tradeify Flex: 50). Empty = all of it");
			Col("Payout cap", "PayoutCap", 80, "Most one payout may be, in dollars. Empty = no cap");
			Chk("Locks on payout", "LocksOnPayout", 100, "Ticked: requesting a payout fixes the minimum balance at start + 'Lock above' at once, even before the balance gets there (Tradeify funded). The engine applies it when it sees the payout leave the balance");
			Col("Payout min", "PayoutMin", 80, "Smallest payout the firm pays, in dollars (Tradeify: 250). Empty = none");
			Col("Win days", "WinDays", 70, "Winning days needed in each payout cycle (Tradeify Flex: 5). Empty = none");
			Col("Win day $", "WinDayMin", 75, "A day counts as winning at this profit or more (Tradeify Flex 50K: 150)");
			Col("x cycle profit", "CycleMult", 90, "One payout may be at most this many times the profit since the last payout (Tradeify Daily: 2). Empty = no such limit");
			Chk("Cycle in profit", "CyclePositive", 95, "Ticked: after the first payout, each cycle must end in profit before the next payout (Tradeify)");
			root.Children.Add(rowsGrid);
			foreach (FirmRule r in def.Rules) rows.Add(FirmRuleRow.From(r));
			Content = root;
		}

		private void Col(string header, string path, double width, string tip)
		{
			rowsGrid.Columns.Add(new DataGridTextColumn { Header = new TextBlock { Text = header, ToolTip = tip }, Binding = new Binding(path) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus }, Width = width });
		}

		private void Chk(string header, string path, double width, string tip)
		{
			rowsGrid.Columns.Add(new DataGridCheckBoxColumn { Header = new TextBlock { Text = header, ToolTip = tip }, Binding = new Binding(path) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, Width = width });
		}

		private static TextBox Field(Grid g, int r, string label, string value, string help)
		{
			g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
			var l = new TextBlock { Text = label, Foreground = Brushes.Gainsboro, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 8, 4) };
			var t = new TextBox { Text = value ?? "", Margin = new Thickness(0, 4, 8, 4) };
			var h = new TextBlock { Text = help, Foreground = Brushes.DarkGray, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 0, 4) };
			Grid.SetRow(l, r); Grid.SetColumn(l, 0); Grid.SetRow(t, r); Grid.SetColumn(t, 1); Grid.SetRow(h, r); Grid.SetColumn(h, 2);
			g.Children.Add(l); g.Children.Add(t); g.Children.Add(h);
			return t;
		}

		private bool Apply()
		{
			rowsGrid.CommitEdit(DataGridEditingUnit.Row, true);
			string n = name.Text.Trim(), p = prefixes.Text.Trim();
			if (n.Length == 0) { MessageBox.Show("Give the firm a name."); return false; }
			if (p.Length == 0) { MessageBox.Show("Say what its account names start with."); return false; }
			TimeSpan? ft = null;
			if (flatten.Text.Trim().Length > 0)
			{
				TimeSpan t;
				if (!TimeSpan.TryParseExact(flatten.Text.Trim(), new[] { @"h\:mm", @"hh\:mm" }, CultureInfo.InvariantCulture, out t)) { MessageBox.Show("Close time must look like 14:53, or be empty."); return false; }
				ft = t;
			}
			TimeSpan? eft = null;
			if (earlyFlatten.Text.Trim().Length > 0)
			{
				TimeSpan t;
				if (!TimeSpan.TryParseExact(earlyFlatten.Text.Trim(), new[] { @"h\:mm", @"hh\:mm" }, CultureInfo.InvariantCulture, out t)) { MessageBox.Show("Early-close time must look like 10:57, or be empty."); return false; }
				eft = t;
			}
			bool broker = brokerage.IsChecked == true;
			var rules = broker ? new List<FirmRule>() : rows.Select(r => r.To()).Where(r => r.Key.Length > 0).ToList();
			if (!broker && rules.Count == 0) { MessageBox.Show("Add at least one rule row (type and size), or tick Brokerage account."); return false; }
			if (rules.Select(r => r.Key).Distinct().Count() != rules.Count) { MessageBox.Show("Two rows have the same type and size."); return false; }
			double fl = 0;
			if (floor.Text.Trim().Length > 0 && (!double.TryParse(floor.Text.Replace(",", "").Replace("$", "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fl) || fl < 0)) { MessageBox.Show("Floor balance must be a number of dollars, or empty."); return false; }
			def.Name = n; def.Prefixes = p; def.Brokerage = broker; def.FlattenTime = ft; def.Rules = rules; def.Floor = fl;
			def.EarlyFlattenTime = eft; def.HedgeGroups = hedgeGroups.IsChecked == true;
			CopyEngine.SaveFirm(def);
			return true;
		}
	}

	// ================================================================ grid row (view model)
	public class AccountRow : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler PropertyChanged;
		private void Set<T>(ref T field, T value, string name)
		{
			if (EqualityComparer<T>.Default.Equals(field, value)) return;
			field = value;
			var h = PropertyChanged;
			if (h != null) h(this, new PropertyChangedEventArgs(name));
		}

		private string account, firm, role, state, position, reason, dayPnl, valueText, ddRoom, targetRoom, capRoom, buffer, withdrawable, payoutGoal, consistency, bestDay, payoutText;
		private string conn = "", unrealized, qty, fromStart, liqAt, dd;
		private bool isGroup, gapAbove;
		private Brush connBrush = Brushes.Transparent, roomBrush = Brushes.Transparent, dayPnlBrush = Brushes.Transparent, unrealBrush = Brushes.Transparent, capBrush = Brushes.Transparent, targetBrush = Brushes.Transparent;
		public bool IsGroup { get { return isGroup; } set { Set(ref isGroup, value, "IsGroup"); } }		// a firm total row or the Total row
		public bool GapAbove { get { return gapAbove; } set { Set(ref gapAbove, value, "GapAbove"); } }	// the first total row: a gap between it and the accounts
		private bool locked;
		private Brush roleBrush = Brushes.Transparent;
		public bool Locked { get { return locked; } set { Set(ref locked, value, "Locked"); } }
		public Brush RoleBrush { get { return roleBrush; } set { Set(ref roleBrush, value, "RoleBrush"); } }
		public string Conn { get { return conn; } set { Set(ref conn, value, "Conn"); } }				// the connection dot, or the count on a group row
		public Brush ConnBrush { get { return connBrush; } set { Set(ref connBrush, value, "ConnBrush"); } }
		public string Unrealized { get { return unrealized; } set { Set(ref unrealized, value, "Unrealized"); } }
		public string Qty { get { return qty; } set { Set(ref qty, value, "Qty"); } }
		public string FromStart { get { return fromStart; } set { Set(ref fromStart, value, "FromStart"); } }
		public string LiqAt { get { return liqAt; } set { Set(ref liqAt, value, "LiqAt"); } }
		public string Dd { get { return dd; } set { Set(ref dd, value, "Dd"); } }
		public Brush RoomBrush { get { return roomBrush; } set { Set(ref roomBrush, value, "RoomBrush"); } }
		public Brush DayPnlBrush { get { return dayPnlBrush; } set { Set(ref dayPnlBrush, value, "DayPnlBrush"); } }
		public Brush UnrealBrush { get { return unrealBrush; } set { Set(ref unrealBrush, value, "UnrealBrush"); } }
		public Brush CapBrush { get { return capBrush; } set { Set(ref capBrush, value, "CapBrush"); } }
		public Brush TargetBrush { get { return targetBrush; } set { Set(ref targetBrush, value, "TargetBrush"); } }
		public string Firm { get { return firm; } set { Set(ref firm, value, "Firm"); } }
		private int orders;
		private bool excluded, blown, watch;
		private ProfileKind profile;
		private string sizeText = "?";
		private Brush stateBrush = Brushes.Transparent, stripeBrush = Brushes.Transparent;
		private string cardsTip;

		public string Account { get { return account; } set { Set(ref account, value, "Account"); } }
		public string Role { get { return role; } set { Set(ref role, value, "Role"); } }
		public ProfileKind Profile { get { return profile; } set { Set(ref profile, value, "Profile"); } }
		public string SizeText { get { return sizeText; } set { Set(ref sizeText, value, "SizeText"); } }
		private List<string> ruleChoices = new List<string>();
		private string ruleLabel = "";
		public List<string> RuleChoices { get { return ruleChoices; } set { Set(ref ruleChoices, value, "RuleChoices"); } }
		public string RuleLabel { get { return ruleLabel; } set { Set(ref ruleLabel, value, "RuleLabel"); } }
		public bool Excluded { get { return excluded; } set { Set(ref excluded, value, "Excluded"); } }
		public bool Watch { get { return watch; } set { Set(ref watch, value, "Watch"); } }
		public bool Blown { get { return blown; } set { Set(ref blown, value, "Blown"); } }
		public string State { get { return state; } set { Set(ref state, value, "State"); } }
		public string Position { get { return position; } set { Set(ref position, value, "Position"); } }
		public int Orders { get { return orders; } set { Set(ref orders, value, "Orders"); } }
		public string DayPnl { get { return dayPnl; } set { Set(ref dayPnl, value, "DayPnl"); } }
		public string Value { get { return valueText; } set { Set(ref valueText, value, "Value"); } }
		public string DdRoom { get { return ddRoom; } set { Set(ref ddRoom, value, "DdRoom"); } }
		public string TargetRoom { get { return targetRoom; } set { Set(ref targetRoom, value, "TargetRoom"); } }
		public string CapRoom { get { return capRoom; } set { Set(ref capRoom, value, "CapRoom"); } }
		public string Consistency { get { return consistency; } set { Set(ref consistency, value, "Consistency"); } }
		public string BestDay { get { return bestDay; } set { Set(ref bestDay, value, "BestDay"); } }
		public string Buffer { get { return buffer; } set { Set(ref buffer, value, "Buffer"); } }
		public string Withdrawable { get { return withdrawable; } set { Set(ref withdrawable, value, "Withdrawable"); } }
		public string PayoutGoal { get { return payoutGoal; } set { Set(ref payoutGoal, value, "PayoutGoal"); } }
		public string PayoutText { get { return payoutText; } set { Set(ref payoutText, value, "PayoutText"); } }
		public string Reason { get { return reason; } set { Set(ref reason, value, "Reason"); } }
		public Brush StateBrush { get { return stateBrush; } set { Set(ref stateBrush, value, "StateBrush"); } }
		public Brush StripeBrush { get { return stripeBrush; } set { Set(ref stripeBrush, value, "StripeBrush"); } }	// worst open card on this account
		public string CardsTip { get { return cardsTip; } set { Set(ref cardsTip, value, "CardsTip"); } }			// its open cards, one per line; null = none
	}

	// ================================================================ tab: the monitor
	public class EvansCopyTraderTab : NTTabPage
	{
		private readonly ObservableCollection<AccountRow> rows = new ObservableCollection<AccountRow>();
		private DataGrid grid;
		private TextBlock leaderText;
		private StackPanel cardsPanel;
		private ScrollViewer cardsScroll;
		private Popup cardsPopup;
		private TextBlock footer, lastLog, shadowBadge;
		private Button bell, copyToggle;
		private MenuItem logMenuItem;
		private DateTime cardsClosedAt = DateTime.MinValue;
		private TextBox logBox;
		private string lastCardsSig = "", lastLogSig = "";
		private bool disposed, refreshing;
		// v0.4.16: dismissed messages are hidden here at once (the engine is told on a worker thread); an account just ticked
		// Blown is off the grid at once, before the engine has taken it off
		private readonly HashSet<int> dismissedCards = new HashSet<int>();
		private readonly HashSet<string> blownNow = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		private List<Card> shownCards = new List<Card>();
		private string layoutSig = "";
		private DateTime layoutSavedAt = DateTime.MinValue;
		// v0.4.4: every shared brush is FROZEN. They are made once, on the thread of the first window; NinjaTrader can open the
		// next window on another thread, and an unfrozen brush bound there throws "Must create DependencySource on same
		// Thread as the DependencyObject" (2026-12-01 12:06, reopening the window). Frozen brushes work on any thread.
		private static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
		private static readonly Brush DarkBack = Frozen(Color.FromRgb(0x1B, 0x1D, 0x22));
		private static readonly Brush PanelBack = Frozen(Color.FromRgb(0x24, 0x27, 0x2E));
		private static readonly Brush LightText = Frozen(Color.FromRgb(0xE6, 0xE8, 0xEC));
		private static readonly Brush DimText = Frozen(Color.FromRgb(0x9A, 0xA0, 0xAA));
		private static readonly Brush Amber = Frozen(Color.FromRgb(0xE6, 0xA2, 0x3C));
		private static readonly Brush Red = Frozen(Color.FromRgb(0xE5, 0x48, 0x4D));
		private static readonly Brush Green = Frozen(Color.FromRgb(0x3F, 0xB9, 0x50));
		private static readonly Brush Blue = Frozen(Color.FromRgb(0x4A, 0x90, 0xE2));
		private static readonly Brush CellGreen = Frozen(Color.FromArgb(0x60, 0x2E, 0x8B, 0x3A));
		private static readonly Brush CellAmber = Frozen(Color.FromArgb(0x70, 0xB8, 0x86, 0x1E));
		private static readonly Brush CellBrown = Frozen(Color.FromArgb(0x80, 0x8B, 0x4A, 0x1E));
		private static readonly Brush CellRed = Frozen(Color.FromArgb(0x90, 0xB0, 0x2A, 0x2E));
		private static readonly Brush GroupBack = Frozen(Color.FromRgb(0x2E, 0x36, 0x46));		// solid, so a total row never reads as an account
		private static readonly Brush SumLine = Frozen(Color.FromRgb(0x9A, 0xA3, 0xB3));		// the line above a total row
		private static readonly Brush GridLine = Frozen(Color.FromRgb(0x33, 0x37, 0x3F));
		private static readonly Brush Selected = Frozen(Color.FromArgb(0x50, 0x4A, 0x90, 0xE2));
		// v0.4.4: styles are per UI thread (a window on another thread builds its own), never shared across threads
		[ThreadStatic] private static Style flatStyle;
		private static Style Flat { get { return flatStyle ?? (flatStyle = FlatButtonStyle()); } }
		private readonly Dictionary<string, AccountRow> groupRows = new Dictionary<string, AccountRow>();
		private readonly AccountRow totalRow = new AccountRow { IsGroup = true, Account = "TOTAL" };
		[ThreadStatic] private static Style baseCell, editorCell;		// editorCell hides a cell's editor (combo, button, checkbox, text entry) on group rows; v0.4.4: per UI thread

		public EvansCopyTraderTab()
		{
			Content = BuildUi();
			CopyEngine.AddRef();
			CopyEngine.Updated += OnEngineUpdated;
			CopyEngine.FirmSetupRequested += OnFirmSetupRequested;
			CopyEngine.Log("monitor window opened");
			RefreshUi();
		}

		protected override string GetHeaderPart(string variable) { return "EvansCopyTrader"; }
		protected override void Restore(XElement element) { }
		protected override void Save(XElement element) { }

		public override void Cleanup()
		{
			if (disposed) return;
			disposed = true;
			CopyEngine.Updated -= OnEngineUpdated;
			CopyEngine.FirmSetupRequested -= OnFirmSetupRequested;
			try { if (LayoutSig() != layoutSig) SaveLayout(); } catch { }
			CopyEngine.Release();
			CopyEngine.Log("monitor window closed (engine keeps running)");
			base.Cleanup();
		}

		private void OnFirmSetupRequested(string account)
		{
			if (disposed) return;
			try
			{
				Dispatcher.BeginInvoke(new Action(() =>
				{
					var def = new FirmDef { Prefixes = CopyEngine.PrefixGuess(account) };
					try { new FirmSetupWindow(def) { Owner = Window.GetWindow(this) }.ShowDialog(); }
					catch (Exception ex) { CopyEngine.Log("firm form: " + ex.Message); }
				}));
			}
			catch { }
		}

		private void OnEngineUpdated()
		{
			if (disposed) return;
			try { Dispatcher.BeginInvoke(new Action(RefreshUi)); } catch { }
		}

		// ---------------------------------------------------------------- layout
		private UIElement BuildUi()
		{
			var root = new DockPanel { Background = DarkBack, LastChildFill = true };

			// ---- top bar: ON/OFF, mode, leader | bell, gear, FLATTEN ALL ----
			var header = new DockPanel { Margin = new Thickness(10, 6, 10, 4) };
			DockPanel.SetDock(header, Dock.Top);

			var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
			bell = new Button { Content = "Messages", Style = Flat, FontSize = 13, Padding = new Thickness(10, 3, 10, 4), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold, MinWidth = 44, ToolTip = "Your messages: every warning and note from the copy trader, with their buttons. Click to open the list; Clear all is at its top." };
			bell.Click += (o, e) =>
			{
				if ((DateTime.Now - cardsClosedAt).TotalMilliseconds < 250) return;		// this click is the one that closed the flyout
				cardsPopup.IsOpen = !cardsPopup.IsOpen;
			};
			right.Children.Add(bell);

			var menu = new ContextMenu();
			menu.Items.Add(MenuEntry("Settings…", () => { try { new EvansCopyTraderSettingsWindow { Owner = Window.GetWindow(this) }.ShowDialog(); } catch (Exception ex) { CopyEngine.Log("settings window: " + ex.Message); } }));
			menu.Items.Add(MenuEntry("Sync now", () => CopyEngine.SyncNow()));
			menu.Items.Add(MenuEntry("Clear all messages", ClearAllCards));
			logMenuItem = MenuEntry("Show log", ToggleLog);
			menu.Items.Add(logMenuItem);
			menu.Items.Add(MenuEntry("Reset columns (show all, default widths)", ResetLayout));
			menu.Items.Add(MenuEntry("Open folder (settings, state, logs)", () => { try { System.Diagnostics.Process.Start("explorer.exe", CopyEngine.Folder); } catch { } }));
			menu.Items.Add(new Separator());
			menu.Items.Add(MenuEntry("Self test (Sim accounts)…", () =>
			{
				if (CopySelfTest.Running) { CopySelfTest.Abort(); return; }
				string chart = ChartInstrumentName() ?? "MES 12-26";
				string[] answer = AskSelfTest(chart, BigSpecFor(chart));
				if (answer == null) return;
				string err = CopySelfTest.Start(answer[0], answer[1]);
				if (err != null) MessageBox.Show(err, "Self test", MessageBoxButton.OK, MessageBoxImage.Warning);
			}));
			Button gear = MakeButton("\u2699", true, "Settings, sync now, clear all messages, log, columns, folder, self test.");
			gear.Style = Flat; gear.FontSize = 16; gear.Padding = new Thickness(9, 0, 9, 2); gear.Margin = new Thickness(0, 0, 2, 0);
			gear.Click += (o, e) => { menu.PlacementTarget = gear; menu.Placement = PlacementMode.Bottom; menu.IsOpen = true; };
			right.Children.Add(gear);

			var cancelOrders = new Button { Content = "CANCEL ORDERS", Background = new SolidColorBrush(Color.FromRgb(0x8A, 0x5A, 0x0E)), Foreground = Brushes.White, FontWeight = FontWeights.Bold, Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(8, 0, 0, 0), BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Cancel the resting orders on every account, the leader included. An account in a trade keeps its stop and target (only orders that would add to the trade go). Positions are not touched. Asks first." };
			cancelOrders.Click += (o, e) =>
			{
				if (MessageBox.Show("Cancel the resting orders on every account?\n\nAccounts in a trade keep their stop and target; only orders that would add to the trade are cancelled. No position is closed." + (CopyEngine.ShadowMode ? "\n\n(Shadow mode: nothing will actually be sent.)" : ""), "Cancel orders", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
				{
					CopyEngine.CancelOrdersKeepProtection("trader pressed Cancel orders");
					RefreshUi();
				}
			};
			right.Children.Add(cancelOrders);

			var flattenAll = new Button { Content = "FLATTEN ALL", Background = new SolidColorBrush(Color.FromRgb(0x8E, 0x1B, 0x22)), Foreground = Brushes.White, FontWeight = FontWeights.Bold, Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(8, 0, 0, 0), BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Cancel every working order and close every position on every account, the leader included. Asks first." };
			flattenAll.Click += (o, e) =>
			{
				if (MessageBox.Show("Cancel every order and close every position on every account?" + (CopyEngine.ShadowMode ? "\n\n(Shadow mode: nothing will actually be sent.)" : ""), "Flatten all", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
					CopyEngine.FlattenAll("trader pressed Flatten all");
			};
			right.Children.Add(flattenAll);
			DockPanel.SetDock(right, Dock.Right);
			header.Children.Add(right);

			var left = new StackPanel { Orientation = Orientation.Horizontal };
			copyToggle = new Button { Content = "OFF", Width = 54, FontWeight = FontWeights.Bold, Padding = new Thickness(0, 3, 0, 3), Margin = new Thickness(0, 0, 10, 0), BorderThickness = new Thickness(0), Foreground = Brushes.White, Background = Amber, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Copying ON / OFF. OFF = paused: nothing is copied or fixed and followers are left as they are. The rules keep running on every account either way." };
			copyToggle.Click += (o, e) => { if (CopyEngine.IsPaused) CopyEngine.Resume(); else CopyEngine.Pause(); RefreshUi(); };
			left.Children.Add(copyToggle);
			shadowBadge = new TextBlock { Text = "", Foreground = Amber, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center };
			left.Children.Add(shadowBadge);
			leaderText = new TextBlock { Foreground = LightText, VerticalAlignment = VerticalAlignment.Center, ToolTip = "The leader: the account you trade. Right-click an account's Role cell to make it the leader." };
			left.Children.Add(leaderText);
			header.Children.Add(left);
			root.Children.Add(header);

			// ---- footer: status left, last log line right (click = log drawer) ----
			var footerBar = new DockPanel { Margin = new Thickness(10, 3, 10, 5) };
			DockPanel.SetDock(footerBar, Dock.Bottom);
			lastLog = new TextBlock { Foreground = DimText, Cursor = Cursors.Hand, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 640, ToolTip = "The last log line. Click to open or close the log." };
			lastLog.MouseLeftButtonUp += (o, e) => ToggleLog();
			DockPanel.SetDock(lastLog, Dock.Right);
			footerBar.Children.Add(lastLog);
			footer = new TextBlock { Foreground = DimText, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 16, 0) };
			footerBar.Children.Add(footer);
			root.Children.Add(footerBar);

			// ---- log drawer (bottom, hidden until asked for) ----
			logBox = new TextBox { IsReadOnly = true, Height = 180, FontFamily = new FontFamily("Consolas"), FontSize = 11, Background = PanelBack, Foreground = LightText, BorderThickness = new Thickness(0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.NoWrap, Margin = new Thickness(10, 0, 10, 0), Visibility = Visibility.Collapsed };
			DockPanel.SetDock(logBox, Dock.Bottom);
			root.Children.Add(logBox);

			// ---- cards flyout (under the bell) ----
			cardsPanel = new StackPanel { Margin = new Thickness(8) };
			cardsScroll = new ScrollViewer { MaxHeight = 560, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = cardsPanel };
			// v0.4.16: the list's title and Clear all, above the scrolling cards
			var cardsTop = new DockPanel { Margin = new Thickness(8, 8, 8, 0) };
			var clearAll = new Button { Content = "Clear all", Padding = new Thickness(12, 3, 12, 3), FontWeight = FontWeights.SemiBold, ToolTip = "Remove every message from the list. A warning you clear stays quiet while it keeps coming back; it shows again if it gets worse, after it has been gone 10 minutes, or the next trading day." };
			clearAll.Click += (o, e) => ClearAllCards();
			DockPanel.SetDock(clearAll, Dock.Right);
			cardsTop.Children.Add(clearAll);
			cardsTop.Children.Add(new TextBlock { Text = "Messages", FontWeight = FontWeights.Bold, Foreground = LightText, VerticalAlignment = VerticalAlignment.Center });
			var cardsBody = new DockPanel();
			DockPanel.SetDock(cardsTop, Dock.Top);
			cardsBody.Children.Add(cardsTop);
			cardsBody.Children.Add(cardsScroll);
			cardsPopup = new Popup { PlacementTarget = bell, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, Width = 420, Child = new Border { Background = PanelBack, BorderBrush = DimText, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Child = cardsBody } };
			cardsPopup.Closed += (o, e) => cardsClosedAt = DateTime.Now;

			// ---- grid (center) ----
			grid = new DataGrid
			{
				AutoGenerateColumns = false,
				CanUserAddRows = false,
				CanUserDeleteRows = false,
				CanUserReorderColumns = true,
				CanUserSortColumns = false,
				IsReadOnly = false,
				HeadersVisibility = DataGridHeadersVisibility.Column,
				SelectionMode = DataGridSelectionMode.Single,
				GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
				Margin = new Thickness(10, 0, 10, 6),
				RowHeight = 24,
				FontSize = 12,
				ItemsSource = rows,
				Background = DarkBack,
				RowBackground = DarkBack,
				AlternatingRowBackground = DarkBack,
				Foreground = LightText,
				BorderThickness = new Thickness(0),
				HorizontalGridLinesBrush = GridLine,
				VerticalGridLinesBrush = GridLine,
				RowHeaderWidth = 0
			};
			// NinjaTrader's DataGrid pieces are styled light; the header and cell styles here keep the grid dark.
			var hdr = new Style(typeof(DataGridColumnHeader));
			hdr.Setters.Add(new Setter(Control.BackgroundProperty, PanelBack));
			hdr.Setters.Add(new Setter(Control.ForegroundProperty, LightText));
			hdr.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(4, 3, 4, 3)));
			hdr.Setters.Add(new Setter(Control.BorderBrushProperty, GridLine));
			hdr.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0, 0, 1, 1)));
			hdr.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
			hdr.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Left));
			var columnsMenu = new ContextMenu();
			columnsMenu.Opened += (o, e) => FillColumnsMenu(columnsMenu);
			hdr.Setters.Add(new Setter(FrameworkElement.ContextMenuProperty, columnsMenu));
			hdr.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, "Right-click for the column chooser"));
			grid.ColumnHeaderStyle = hdr;
			baseCell = new Style(typeof(DataGridCell));
			baseCell.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
			baseCell.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
			baseCell.Setters.Add(new Setter(Control.ForegroundProperty, LightText));
			baseCell.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));
			var sel = new Trigger { Property = DataGridCell.IsSelectedProperty, Value = true };
			sel.Setters.Add(new Setter(Control.BackgroundProperty, Selected));
			sel.Setters.Add(new Setter(Control.ForegroundProperty, LightText));
			baseCell.Triggers.Add(sel);
			var sumTrig = new DataTrigger { Binding = new Binding("IsGroup"), Value = true };		// v0.3.1: a sum line above every total row
			sumTrig.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0, 2, 0, 0)));
			sumTrig.Setters.Add(new Setter(Control.BorderBrushProperty, SumLine));
			baseCell.Triggers.Add(sumTrig);
			grid.CellStyle = baseCell;
			var rowStyle = new Style(typeof(DataGridRow));
			rowStyle.Setters.Add(new Setter(DataGridRow.BackgroundProperty, new Binding("StateBrush")));
			rowStyle.Setters.Add(new Setter(DataGridRow.BorderBrushProperty, new Binding("StripeBrush")));		// the account's worst open card
			rowStyle.Setters.Add(new Setter(DataGridRow.BorderThicknessProperty, new Thickness(4, 0, 0, 0)));
			rowStyle.Setters.Add(new Setter(DataGridRow.ToolTipProperty, new Binding("CardsTip")));
			var groupRowTrig = new DataTrigger { Binding = new Binding("IsGroup"), Value = true };
			groupRowTrig.Setters.Add(new Setter(DataGridRow.FontWeightProperty, FontWeights.Bold));
			rowStyle.Triggers.Add(groupRowTrig);
			var gapTrig = new DataTrigger { Binding = new Binding("GapAbove"), Value = true };		// v0.3.1: space between the accounts and the totals
			gapTrig.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 14, 0, 0)));
			rowStyle.Triggers.Add(gapTrig);
			grid.RowStyle = rowStyle;

			// On a total row an editor cell shows only its background and the sum line (no button, combo or checkbox).
			// v0.3.1: an empty cell template instead of Opacity 0, which also hid the sum line in these columns.
			editorCell = new Style(typeof(DataGridCell)) { BasedOn = baseCell };
			var emptyCell = new FrameworkElementFactory(typeof(Border));
			emptyCell.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
			emptyCell.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
			emptyCell.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
			var groupTrig = new DataTrigger { Binding = new Binding("IsGroup"), Value = true };
			groupTrig.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(DataGridCell)) { VisualTree = emptyCell }));
			groupTrig.Setters.Add(new Setter(UIElement.IsHitTestVisibleProperty, false));
			editorCell.Triggers.Add(groupTrig);

			grid.Columns.Add(Colored("", "Conn", "ConnBrush", false, 26, "Connection: green = up, grey = down, amber = price feed stale. On a firm row: how many accounts"));
			grid.Columns.Add(Text("Account", "Account", 150, "The account name as the connection reports it"));
			grid.Columns.Add(Text("Firm", "Firm", 95, "Prop firm, read from the account name. Decides which rule table applies"));
			var roleCol = new DataGridTemplateColumn { Header = HeaderWithTip("Role", "Click to switch follower <-> watch. Right-click for Make leader. LEADER = the account you trade; follower = copies it; watch = rules only, you trade it by hand. Every connected account has the rules on"), Width = DataGridLength.Auto, MinWidth = 70, CellStyle = editorCell };
			var roleFactory = new FrameworkElementFactory(typeof(Button));
			roleFactory.SetValue(FrameworkElement.StyleProperty, Flat);
			roleFactory.SetBinding(ContentControl.ContentProperty, new Binding("Role"));
			roleFactory.SetBinding(Control.ForegroundProperty, new Binding("RoleBrush"));
			roleFactory.SetValue(Control.FontWeightProperty, FontWeights.SemiBold);
			roleFactory.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
			roleFactory.SetValue(Button.ToolTipProperty, "Click: follower <-> watch. Right-click: make leader, mark a payout request on a funded account, or end micros only");
			roleFactory.AddHandler(Button.ClickEvent, new RoutedEventHandler((o, e) => CycleRole(((FrameworkElement)o).DataContext as AccountRow)));
			roleFactory.AddHandler(UIElement.MouseRightButtonUpEvent, new MouseButtonEventHandler((o, e) =>
			{
				var b = (FrameworkElement)o;
				var r = b.DataContext as AccountRow;
				if (r == null || r.IsGroup) return;
				e.Handled = true;
				var m = new ContextMenu { PlacementTarget = b };
				m.Items.Add(MenuEntry(r.Role == "LEADER" ? "Stop leading" : "Make leader", () => ApplyRole(r.Account, r.Role == "LEADER" ? "leader-off" : "leader")));
				m.Items.Add(new Separator());
				m.Items.Add(MenuEntry("Follower (copies the leader)", () => ApplyRole(r.Account, "follower")));
				m.Items.Add(MenuEntry("Watch (rules only, trade by hand)", () => ApplyRole(r.Account, "watch")));
				// v0.2.7: end micros only by hand (it ends by itself at the back-to-full-size room, once flat)
				if (CopyEngine.IsMicroOnly(r.Account))
				{
					m.Items.Add(new Separator());
					m.Items.Add(MenuEntry("Full size now (end micros only)", () =>
					{
						if (MessageBox.Show("End micros only on " + r.Account + " now?\n\nFull-size contracts are allowed again at once. If the room falls to the drawdown buffer again, the account is closed and goes back to micros only.", "Full size now", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
						string refused = CopyEngine.EndMicroOnly(r.Account);
						if (refused.Length > 0) MessageBox.Show(refused, "Still micros only", MessageBoxButton.OK, MessageBoxImage.Information);
					}));
				}
				// v0.2.11: no "Payout requested" entry any more (user: a payout goal instead of a button). The engine marks the
				// request itself when it sees the payout leave the balance (CopyEngine.NewPayoutCycle).
				m.IsOpen = true;
			}));
			roleCol.CellTemplate = new DataTemplate { VisualTree = roleFactory };
			grid.Columns.Add(roleCol);
			var rulesCol = new DataGridTemplateColumn { Header = HeaderWithTip("Rules", "The rule row this account lives under: Take Profit's Test / PRO by size, or a row of the firm you set up. Guessed from the cash balance; change it if wrong"), Width = DataGridLength.Auto, MinWidth = 90, CellStyle = editorCell };
			var comboFactory = new FrameworkElementFactory(typeof(ComboBox));
			comboFactory.SetBinding(ComboBox.ItemsSourceProperty, new Binding("RuleChoices"));
			comboFactory.SetBinding(ComboBox.SelectedItemProperty, new Binding("RuleLabel") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
			comboFactory.SetValue(FrameworkElement.MarginProperty, new Thickness(1));
			comboFactory.SetValue(Control.FontSizeProperty, 11.0);
			comboFactory.SetValue(Control.PaddingProperty, new Thickness(4, 0, 4, 0));
			comboFactory.SetValue(FrameworkElement.MinHeightProperty, 0.0);
			rulesCol.CellTemplate = new DataTemplate { VisualTree = comboFactory };
			grid.Columns.Add(rulesCol);
			var closeCol = new DataGridTemplateColumn { Header = HeaderWithTip("Out", "Close this account now: cancel its orders, close its position and switch it to watch (rules only, no copying). Asks first"), Width = DataGridLength.Auto, MinWidth = 56, CellStyle = editorCell };
			var closeFactory = new FrameworkElementFactory(typeof(Button));
			closeFactory.SetValue(FrameworkElement.StyleProperty, Flat);
			closeFactory.SetValue(Button.ContentProperty, "close");
			closeFactory.SetValue(Button.ToolTipProperty, "Cancel orders, close the position and switch this account to watch");
			closeFactory.AddHandler(Button.ClickEvent, new RoutedEventHandler((o, e) =>
			{
				var r = ((FrameworkElement)o).DataContext as AccountRow;
				if (r == null || r.IsGroup) return;
				if (MessageBox.Show("Close " + r.Account + " now and stop copying to it? It becomes watch: rules only." + (CopyEngine.ShadowMode ? " (Shadow mode: nothing is sent. Close the position by hand.)" : ""), "Close", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
					CopyEngine.CloseAndExclude(r.Account);
			}));
			closeCol.CellTemplate = new DataTemplate { VisualTree = closeFactory };
			grid.Columns.Add(closeCol);
			var unlockCol = new DataGridTemplateColumn { Header = HeaderWithTip("Lock", "Clear a floor, daily-cap or rejection lock on this account so copying resumes. A passed lock cannot be cleared. Greyed out when the account is not locked. The drawdown buffer no longer locks: it switches to micros only (right-click the Role cell for Full size now)"), Width = DataGridLength.Auto, MinWidth = 60, CellStyle = editorCell };
			var unlockFactory = new FrameworkElementFactory(typeof(Button));
			unlockFactory.SetValue(FrameworkElement.StyleProperty, Flat);
			unlockFactory.SetValue(Button.ContentProperty, "unlock");
			unlockFactory.SetBinding(UIElement.IsEnabledProperty, new Binding("Locked"));
			unlockFactory.SetValue(Button.ToolTipProperty, "Clear this account's drawdown / floor / cap lock");
			unlockFactory.AddHandler(Button.ClickEvent, new RoutedEventHandler((o, e) =>
			{
				var r = ((FrameworkElement)o).DataContext as AccountRow;
				if (r == null || r.IsGroup) return;
				if (MessageBox.Show("Clear the lock on " + r.Account + "? The engine will copy to it again and the rule that locked it is armed again from the current numbers.", "Unlock", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
					CopyEngine.ClearLock(r.Account);
			}));
			unlockCol.CellTemplate = new DataTemplate { VisualTree = unlockFactory };
			grid.Columns.Add(unlockCol);
			// v0.4.16: a plain check box that acts on the click (the grid's check box column needed a second click or a click
			// elsewhere before it counted, then waited on the engine). Not focusable, so the grid keeps refreshing.
			var blownCol = new DataGridTemplateColumn { Header = HeaderWithTip("Blown", "Tick when the firm blew this account: it leaves the dashboard at once and is never copied, fixed or cancelled again. It comes back by itself when it connects with a fresh start balance (subscription reset). To undo, take the name out of Settings > Blown accounts."), Width = DataGridLength.Auto, MinWidth = 50, CellStyle = editorCell };
			var blownFactory = new FrameworkElementFactory(typeof(CheckBox));
			blownFactory.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
			blownFactory.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
			blownFactory.SetValue(UIElement.FocusableProperty, false);
			blownFactory.SetBinding(ToggleButton.IsCheckedProperty, new Binding("Blown") { Mode = BindingMode.OneWay });
			blownFactory.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnBlownClick));
			blownCol.CellTemplate = new DataTemplate { VisualTree = blownFactory };
			grid.Columns.Add(blownCol);
			grid.Columns.Add(Text("Pos", "Position", 90, "Open position, + long / - short, contracts and instrument"));
			grid.Columns.Add(Num("Qty", "Qty", 42, "Open size in minis-equivalent (10 micros = 1). Firm rows: the sum"));
			grid.Columns.Add(Num("Orders", "Orders", 54, "Working orders on the account"));
			grid.Columns.Add(Colored("Unrealized", "Unrealized", "UnrealBrush", false, 80, "Open P&L at the last price"));
			grid.Columns.Add(Colored("Day P&L", "DayPnl", "DayPnlBrush", false, 80, "Profit since the 16:00 day roll, realized plus unrealized. A ~ means the day start was estimated"));
			grid.Columns.Add(Num("Value", "Value", 80, "Net liquidation: cash balance plus unrealized P&L at the last price"));
			grid.Columns.Add(Num("From start", "FromStart", 80, "Value less the rule row's starting balance: the account's profit so far"));
			grid.Columns.Add(Num("Liquidate at", "LiqAt", 90, "The balance where the firm closes the account, as the engine computes it (the trailing minimum balance, or your floor on a brokerage account). The engine closes the account at this plus the drawdown buffer, then trades it in micros only. The Room column next to it is colored by how far away it is"));
			grid.Columns.Add(Colored("Room", "DdRoom", "RoomBrush", true, 70, "Dollars above the liquidation level. Color = what is left above the drawdown buffer, as a share of the rule's drawdown: green over half, amber over a quarter, brown below that, red at or under the buffer (micros only)"));
			grid.Columns.Add(Text("DD", "Dd", 52, "How the drawdown trails: Trail = intraday with unrealized, EOD = end-of-day balances, Locked = the minimum has stopped moving (funded account past its lock level)"));
			grid.Columns.Add(Colored("To target", "TargetRoom", "TargetBrush", false, 76, "Dollars to the profit target, raised when the consistency rule requires it. Blank on funded accounts"));
			grid.Columns.Add(Colored("Cap room", "CapRoom", "CapBrush", false, 76, "Dollars you can still make today without raising the consistency goal. Blank on funded accounts"));
			grid.Columns.Add(new DataGridTextColumn { Header = HeaderWithTip("Best day", "The biggest day so far, as the engine saw it. Type a number to set it by hand"), Binding = new Binding("BestDay") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus }, Width = DataGridLength.Auto, MinWidth = 72, CellStyle = editorCell, ElementStyle = CellText(true), EditingElementStyle = EditBox() });
			grid.Columns.Add(Text("Consistency", "Consistency", 112, "The consistency rule, with the firm's percent: your best day may be at most that share of your total profit when you reach the target (Take Profit: under 50%, Tradeify Select eval: 40%). ok = no day has moved the goal. breached = a day did, and this is the profit that clears it. cleared = it was breached and the profit has passed the raised goal. Empty = no rule on this account"));
			grid.Columns.Add(Num("Buffer", "Buffer", 70, "Funded: dollars above (+) or below (-) the payout buffer"));
			grid.Columns.Add(Num("Withdrawable", "Withdrawable", 96, "Funded: what you could request now, after the profit split and any fee. Firm rows: the sum"));
			grid.Columns.Add(new DataGridTextColumn { Header = HeaderWithTip("Payout goal", "Funded accounts: type Max for the biggest payout the firm allows, or the dollars you want to take home (after the firm's split). More than one payout can pay is refused. When the balance and every payout condition are met (after slippage and commission), the account is closed and locked until the payout leaves the balance; then a new cycle starts. Empty = no goal"), Binding = new Binding("PayoutGoal") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus }, Width = DataGridLength.Auto, MinWidth = 88, CellStyle = editorCell, ElementStyle = CellText(true), EditingElementStyle = EditBox() });
			grid.Columns.Add(Text("Payout", "PayoutText", 260, "The payout goal in plain words: what you take home at what balance and the winning days so far; Ready when every condition is met (locked until paid); Winning day banked when the balance is there and today is a winning day (closed for the rest of the day)"));
			var reason = Text("State", "Reason", 200, "The account's state (Copying, Locked, Drifting, Unreachable, Excluded…) and why, or what is still missing");
			reason.Width = new DataGridLength(1, DataGridLengthUnitType.Star);
			reason.MinWidth = 160;
			grid.Columns.Add(reason);
			grid.CellEditEnding += OnCellEditEnding;
			root.Children.Add(grid);
			LoadLayout();

			return root;
		}

		private static MenuItem MenuEntry(string header, Action click)
		{
			var m = new MenuItem { Header = header };
			m.Click += (o, e) => { try { click(); } catch (Exception ex) { CopyEngine.Log("menu " + header + ": " + ex.Message); } };
			return m;
		}

		private void ToggleLog()
		{
			bool show = logBox.Visibility != Visibility.Visible;
			logBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
			logMenuItem.Header = show ? "Hide log" : "Show log";
			lastLogSig = "";
			RefreshUi();
		}

		private static object HeaderWithTip(string header, string tip)
		{
			return new TextBlock { Text = header, ToolTip = tip };
		}

		private static DataGridTextColumn Text(string header, string path, double width, string tip)
		{
			return new DataGridTextColumn { Header = HeaderWithTip(header, tip), Binding = new Binding(path) { Mode = BindingMode.OneWay }, Width = DataGridLength.Auto, MinWidth = width > 0 ? width : 20, IsReadOnly = true, ElementStyle = CellText(false) };
		}

		/// <summary>The TextBlock inside a cell: padded, vertically centered, left or right aligned.</summary>
		private static Style CellText(bool right)
		{
			var es = new Style(typeof(TextBlock));
			es.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(4, 0, 4, 0)));
			es.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
			es.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, right ? TextAlignment.Right : TextAlignment.Left));
			return es;
		}

		/// <summary>The TextBox while a cell is being typed into (Best day, Payout goal).</summary>
		private static Style EditBox()
		{
			var es = new Style(typeof(TextBox));
			es.Setters.Add(new Setter(Control.BackgroundProperty, PanelBack));
			es.Setters.Add(new Setter(Control.ForegroundProperty, LightText));
			es.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
			es.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(3, 0, 3, 0)));
			return es;
		}

		/// <summary>A small flat button: thin border, transparent until hovered. Used in the grid and the top bar.</summary>
		private static Style FlatButtonStyle()
		{
			var st = new Style(typeof(Button));
			st.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
			st.Setters.Add(new Setter(Control.ForegroundProperty, LightText));
			st.Setters.Add(new Setter(Control.BorderBrushProperty, Frozen(Color.FromRgb(0x55, 0x5B, 0x66))));
			st.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(7, 0, 7, 1)));
			st.Setters.Add(new Setter(Control.FontSizeProperty, 11.0));
			st.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(2, 2, 2, 2)));
			st.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
			var border = new FrameworkElementFactory(typeof(Border));
			border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
			border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
			border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
			border.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
			border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
			var cp = new FrameworkElementFactory(typeof(ContentPresenter));
			cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
			cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
			border.AppendChild(cp);
			var tpl = new ControlTemplate(typeof(Button)) { VisualTree = border };
			var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
			hover.Setters.Add(new Setter(Control.BackgroundProperty, Frozen(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF))));
			tpl.Triggers.Add(hover);
			var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
			off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.3));
			tpl.Triggers.Add(off);
			st.Setters.Add(new Setter(Control.TemplateProperty, tpl));
			return st;
		}

		private static DataGridComboBoxColumn Combo(string header, System.Collections.IEnumerable items, string path, double width, string tip)
		{
			return new DataGridComboBoxColumn { Header = HeaderWithTip(header, tip), ItemsSource = items, SelectedItemBinding = new Binding(path) { Mode = BindingMode.TwoWay }, Width = width };
		}

		private static DataGridCheckBoxColumn Check(string header, string path, double width, string tip)
		{
			return new DataGridCheckBoxColumn { Header = HeaderWithTip(header, tip), Binding = new Binding(path) { Mode = BindingMode.TwoWay }, Width = DataGridLength.Auto, MinWidth = width, CellStyle = editorCell };
		}

		/// <summary>A read-only number column, right aligned.</summary>
		private static DataGridTextColumn Num(string header, string path, double width, string tip)
		{
			DataGridTextColumn col = Text(header, path, width, tip);
			col.ElementStyle = CellText(true);
			return col;
		}

		/// <summary>A read-only column whose cell background (or text color) follows a Brush property of the row.</summary>
		private static DataGridTextColumn Colored(string header, string path, string brushPath, bool background, double width, string tip)
		{
			DataGridTextColumn col = Num(header, path, width, tip);
			var st = new Style(typeof(DataGridCell)) { BasedOn = baseCell };
			st.Setters.Add(new Setter(background ? Control.BackgroundProperty : Control.ForegroundProperty, new Binding(brushPath)));
			col.CellStyle = st;
			return col;
		}

		private static string ColumnName(DataGridColumn col)
		{
			var tb = col.Header as TextBlock;
			string n = tb != null ? tb.Text : Convert.ToString(col.Header, CultureInfo.InvariantCulture);
			return string.IsNullOrEmpty(n) ? "Conn" : n;
		}

		// ---------------------------------------------------------------- roles (Role cell)
		private void CycleRole(AccountRow r)
		{
			if (r == null || r.IsGroup) return;
			if (r.Role == "LEADER") { ApplyRole(r.Account, "leader-off"); return; }
			ApplyRole(r.Account, r.Role == "follower" ? "watch" : "follower");
		}

		/// <summary>leader, leader-off, follower or watch. Leader changes ask first.</summary>
		private void ApplyRole(string account, string role)
		{
			bool isLeader = string.Equals(CopyEngine.LeaderName, account, StringComparison.OrdinalIgnoreCase);
			if (role == "leader")
			{
				if (isLeader) return;
				if (MessageBox.Show("Make " + account + " the LEADER?\n\nEvery follower will copy its trades and be fixed to match its positions.", "Change leader", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
				CopyEngine.SetWatch(account, false);
				CopyEngine.SetLeader(account);
				RefreshUi();
				return;
			}
			if (isLeader)
			{
				if (MessageBox.Show(account + " stops being the leader. Nothing is copied until you pick another one. Continue?", "Remove leader", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
				CopyEngine.SetLeader("");
				if (role == "leader-off") { RefreshUi(); return; }
			}
			switch (role)
			{
				case "follower": CopyEngine.SetWatch(account, false); break;
				case "watch": CopyEngine.SetWatch(account, true); break;
			}
			RefreshUi();
		}

		// ---------------------------------------------------------------- column layout (ui.txt)
		private static string LayoutFile { get { return System.IO.Path.Combine(CopyEngine.Folder, "ui.txt"); } }
		private static readonly string[] DefaultHidden = { "Firm", "DD", "Buffer", "Payout goal" };

		private string LayoutSig()
		{
			return string.Join("\n", grid.Columns.Select(c => "col|" + ColumnName(c) + "|" + (c.Visibility == Visibility.Visible ? "1" : "0") + "|" + Math.Round(c.ActualWidth).ToString(CultureInfo.InvariantCulture) + "|" + c.DisplayIndex.ToString(CultureInfo.InvariantCulture)));
		}

		private void LoadLayout()
		{
			try
			{
				if (!System.IO.File.Exists(LayoutFile))
				{
					// First run: columns that repeat something on screen (Firm is in the firm row, DD is per firm) or
					// only matter on funded accounts start hidden. Right-click a header to bring any of them back.
					foreach (DataGridColumn c in grid.Columns)
						if (DefaultHidden.Contains(ColumnName(c))) c.Visibility = Visibility.Collapsed;
					layoutSig = LayoutSig();
					return;
				}
				var order = new List<KeyValuePair<int, DataGridColumn>>();
				foreach (string line in System.IO.File.ReadAllLines(LayoutFile))
				{
					string[] p = line.Split('|');
					if (p.Length < 3 || p[0] != "col") continue;
					DataGridColumn col = grid.Columns.FirstOrDefault(c => ColumnName(c) == p[1]);
					if (col == null) continue;
					col.Visibility = p[2] == "1" ? Visibility.Visible : Visibility.Collapsed;
					double w; int ix;
					if (p.Length > 3 && double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out w) && w >= 20 && col.Width.UnitType != DataGridLengthUnitType.Star) col.Width = new DataGridLength(w);
					if (p.Length > 4 && int.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out ix)) order.Add(new KeyValuePair<int, DataGridColumn>(ix, col));
				}
				int i = 0;
				foreach (var kv in order.OrderBy(k => k.Key)) kv.Value.DisplayIndex = Math.Min(i++, grid.Columns.Count - 1);
			}
			catch (Exception ex) { CopyEngine.Log("column layout load: " + ex.Message); }
			layoutSig = LayoutSig();
		}

		private void SaveLayout()
		{
			try { layoutSig = LayoutSig(); System.IO.File.WriteAllText(LayoutFile, layoutSig); layoutSavedAt = DateTime.Now; }
			catch (Exception ex) { CopyEngine.Log("column layout save: " + ex.Message); }
		}

		private void ResetLayout()
		{
			int i = 0;
			foreach (DataGridColumn c in grid.Columns) { c.Visibility = DefaultHidden.Contains(ColumnName(c)) ? Visibility.Collapsed : Visibility.Visible; if (c.Width.UnitType != DataGridLengthUnitType.Star) c.Width = DataGridLength.Auto; c.DisplayIndex = i++; }
			try { if (System.IO.File.Exists(LayoutFile)) System.IO.File.Delete(LayoutFile); } catch { }
			layoutSig = LayoutSig();
		}

		/// <summary>The header's right-click menu: one checkable entry per column.</summary>
		private void FillColumnsMenu(ContextMenu m)
		{
			m.Items.Clear();
			foreach (DataGridColumn c in grid.Columns.OrderBy(c => c.DisplayIndex))
			{
				DataGridColumn col = c;
				var item = new MenuItem { Header = ColumnName(col), IsCheckable = true, IsChecked = col.Visibility == Visibility.Visible, StaysOpenOnClick = true };
				item.Click += (o, e) => { col.Visibility = item.IsChecked ? Visibility.Visible : Visibility.Collapsed; SaveLayout(); };
				m.Items.Add(item);
			}
			m.Items.Add(new Separator());
			m.Items.Add(MenuEntry("Reset columns", ResetLayout));
		}

		/// <summary>The instrument of the chart the trader is on: the active chart window, or any chart.</summary>
		private static string ChartInstrumentName()
		{
			string active = null, any = null;
			try
			{
				foreach (Window w in Core.Globals.AllWindows.ToList())
				{
					var chart = w as NinjaTrader.Gui.Chart.Chart;
					if (chart == null) continue;
					try
					{
						// v0.4.1: at most half a second per chart (a busy chart thread must not freeze this window too)
						chart.Dispatcher.Invoke(new Action(() =>
						{
							var cc = chart.ActiveChartControl;
							if (cc == null || cc.Instrument == null) return;
							if (any == null) any = cc.Instrument.FullName;
							if (chart.IsActive) active = cc.Instrument.FullName;
						}), System.Windows.Threading.DispatcherPriority.Send, System.Threading.CancellationToken.None, TimeSpan.FromMilliseconds(500));
					}
					catch { }
				}
			}
			catch (Exception ex) { CopyEngine.Log("chart instrument lookup: " + ex.Message); }
			return active ?? any;
		}

		/// <summary>MES 12-26 -> ES 12-26 x3; an outright mini stays itself x3.</summary>
		private static string BigSpecFor(string small)
		{
			string name = small ?? "";
			int sp = name.IndexOf(' ');
			string root = sp > 0 ? name.Substring(0, sp) : name, rest = sp > 0 ? name.Substring(sp) : "";
			string up = root.ToUpperInvariant();
			if (up == "M2K") root = "RTY";
			else if (up.Length == 3 && up.StartsWith("M")) root = root.Substring(1);
			return root + rest + " x3";
		}

		/// <summary>The self test prompt: two fields, pre-filled from the chart. Returns null when cancelled.</summary>
		private string[] AskSelfTest(string small, string big)
		{
			var w = new Window { Title = "EvansCopyTrader self test", Width = 560, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = Window.GetWindow(this), ResizeMode = ResizeMode.NoResize, Background = DarkBack };
			var panel = new StackPanel { Margin = new Thickness(14) };
			panel.Children.Add(new TextBlock { Text = "Instrument for the mechanics, taken from your chart:", Foreground = LightText, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
			var boxSmall = new TextBox { Text = small, Margin = new Thickness(0, 0, 0, 12) };
			panel.Children.Add(boxSmall);
			panel.Children.Add(new TextBlock { Text = "Instrument and size for the big-move scenarios (daily cap, drawdown), so a few points are enough. Lower the size if the Sim rejects it for margin:", Foreground = LightText, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
			var boxBig = new TextBox { Text = big };
			panel.Children.Add(boxBig);
			var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
			var ok = new Button { Content = "Run", Padding = new Thickness(14, 3, 14, 3), Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
			var cancel = new Button { Content = "Cancel", Padding = new Thickness(14, 3, 14, 3), IsCancel = true };
			ok.Click += (o, e) => { w.DialogResult = true; w.Close(); };
			buttons.Children.Add(ok); buttons.Children.Add(cancel);
			panel.Children.Add(buttons);
			w.Content = panel;
			boxSmall.Focus(); boxSmall.SelectAll();
			if (w.ShowDialog() != true || string.IsNullOrWhiteSpace(boxSmall.Text)) return null;
			return new[] { boxSmall.Text.Trim(), boxBig.Text.Trim() };
		}

		/// <summary>A one-line prompt. Returns null when cancelled.</summary>
		private string AskText(string question, string initial)
		{
			var w = new Window { Title = "EvansCopyTrader", Width = 520, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = Window.GetWindow(this), ResizeMode = ResizeMode.NoResize, Background = DarkBack };
			var panel = new StackPanel { Margin = new Thickness(14) };
			panel.Children.Add(new TextBlock { Text = question, Foreground = LightText, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
			var box = new TextBox { Text = initial };
			panel.Children.Add(box);
			var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
			var ok = new Button { Content = "Run", Padding = new Thickness(14, 3, 14, 3), Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
			var cancel = new Button { Content = "Cancel", Padding = new Thickness(14, 3, 14, 3), IsCancel = true };
			ok.Click += (o, e) => { w.DialogResult = true; w.Close(); };
			buttons.Children.Add(ok); buttons.Children.Add(cancel);
			panel.Children.Add(buttons);
			w.Content = panel;
			box.Focus(); box.SelectAll();
			return w.ShowDialog() == true ? box.Text : null;
		}

		private static Button MakeButton(string text, bool enabled, string tip)
		{
			return new Button { Content = text, IsEnabled = enabled, ToolTip = tip, Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(10, 3, 10, 3), VerticalAlignment = VerticalAlignment.Center };
		}

		private void OnCellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
		{
			if (e.EditAction != DataGridEditAction.Commit) return;
			var row = e.Row.Item as AccountRow;
			if (row == null || row.IsGroup) return;
			string header = ColumnName(e.Column);
			// The binding writes the row after this handler returns; read it on the next dispatcher pass.
			Dispatcher.BeginInvoke(new Action(() =>
			{
				switch (header)
				{
					case "Payout goal":
						string refused = CopyEngine.SetPayoutGoal(row.Account, row.PayoutGoal);
						if (refused.Length > 0)
						{
							MessageBox.Show(refused, "Payout goal not set", MessageBoxButton.OK, MessageBoxImage.Information);
							row.PayoutGoal = "";		// the next refresh shows the goal the engine kept
						}
						break;
					case "Best day":
						double b;
						CopyEngine.SetBestDay(row.Account, double.TryParse((row.BestDay ?? "").Replace(",", "").Replace("$", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out b) ? b : double.NaN);
						break;
				}
			}), System.Windows.Threading.DispatcherPriority.Background);
		}

		// ---------------------------------------------------------------- refresh
		private static string Money(double v) { return double.IsNaN(v) ? "" : v.ToString("N0", CultureInfo.InvariantCulture); }
		private static string GoalText(AccountInfo ai) { return ai.PayoutGoalMax ? "Max" : Money(ai.PayoutGoal); }

		/// <summary>The consistency rule in one word, prefixed with the firm's percent: ok (no day has moved the goal), breached (a day
		/// did; this profit clears it), cleared (it did and the profit got there). The goal itself comes from the engine (AdjustedTarget).</summary>
		private static string ConsistencyText(AccountInfo ai)
		{
			if (ai.Rules == null || ai.Rules.ConsistencyPct <= 0 || ai.Rules.ProfitTarget <= 0) return "";
			string pct = Math.Round(ai.Rules.ConsistencyPct >= 0.49 && ai.Rules.ConsistencyPct < 0.5 ? 50 : ai.Rules.ConsistencyPct * 100) + "%";	// TPT's row carries 49 to stay under half
			double needed = ai.AdjustedTarget;
			if (double.IsNaN(needed) || needed <= ai.Rules.ProfitTarget) return pct + " · ok";		// the goal is still the normal target
			double profit = double.IsNaN(ai.TotalProfit) ? 0 : ai.TotalProfit;
			return pct + (profit > needed ? " · cleared" : " · breached · needs " + Money(needed));
		}
		private static string MoneySigned(double v) { return double.IsNaN(v) ? "" : (v >= 0 ? "+" : "") + v.ToString("N0", CultureInfo.InvariantCulture); }

		private void RefreshUi()
		{
			if (disposed) return;
			if (CopyEngine.IsSuperseded)
			{
				shadowBadge.Text = "OLD BUILD: close this window and reopen it from New > EvansCopyTrader";
				shadowBadge.Foreground = Red;
				return;
			}
			List<AccountInfo> infos = CopyEngine.Snapshot();
			List<Card> cards = CopyEngine.Cards(true);
			// v0.4.16: what the trader just dismissed or ticked Blown is gone at once; forgotten here once the engine agrees
			dismissedCards.RemoveWhere(id => !cards.Any(c => c.Id == id));
			cards = cards.Where(c => !dismissedCards.Contains(c.Id)).ToList();
			if (blownNow.Count > 0)
			{
				blownNow.RemoveWhere(n => !infos.Any(a => string.Equals(a.Name, n, StringComparison.OrdinalIgnoreCase)));
				infos = infos.Where(a => !blownNow.Contains(a.Name)).ToList();
			}

			// ---- copy toggle and mode text ----
			bool paused = CopyEngine.IsPaused;
			copyToggle.Content = paused ? "OFF" : "ON";
			copyToggle.Background = paused ? Amber : Green;
			if (CopyEngine.ShadowMode) { shadowBadge.Text = "SHADOW: no orders are sent" + (CopyEngine.TestMode ? " (test mode, Sim accounts)" : ""); shadowBadge.Foreground = Amber; }
			else if (paused) { shadowBadge.Text = "paused: nothing is copied or fixed"; shadowBadge.Foreground = Amber; }
			else if (CopyEngine.TestMode) { shadowBadge.Text = "TEST MODE: copying live on Sim accounts"; shadowBadge.Foreground = Blue; }
			else if (CopyEngine.LeaderName.Length == 0) { shadowBadge.Text = "nothing is copied: no leader. Rules run on every account"; shadowBadge.Foreground = Amber; }
			else { shadowBadge.Text = "copying to " + infos.Count(a => a.Connected && !a.Watch && !a.IsLeader) + " follower(s)"; shadowBadge.Foreground = Green; }

			// ---- leader ----
			string leader = CopyEngine.LeaderName;
			leaderText.Text = leader.Length > 0 ? "Leader  " + leader : "no leader \u00B7 right-click a Role cell";
			leaderText.Foreground = leader.Length > 0 ? LightText : Amber;

			// ---- rows ----
			foreach (AccountInfo ai in infos)
			{
				AccountRow row = rows.FirstOrDefault(r => r.Account == ai.Name);
				if (row == null)
				{
					row = new AccountRow { Account = ai.Name, Profile = ai.Profile, SizeText = CopyEngine.SizeLabel(ai.Size), Excluded = ai.Excluded, Watch = ai.Watch, PayoutGoal = GoalText(ai), BestDay = Money(ai.BestDay) };
					row.PropertyChanged += (o, e) =>
					{
						if (e.PropertyName != "RuleLabel" || refreshing) return;
						var r = (AccountRow)o;
						if (!string.IsNullOrEmpty(r.RuleLabel)) CopyEngine.SetRules(r.Account, r.RuleLabel);
					};
					rows.Add(row);
				}
				bool editing = grid.IsKeyboardFocusWithin;
				if (!editing)
				{
					refreshing = true;
					try
					{
						List<string> choices = CopyEngine.RuleChoices(ai);
						if (!row.RuleChoices.SequenceEqual(choices)) row.RuleChoices = choices;
						string label = CopyEngine.RuleLabel(ai);
						if (row.RuleLabel != label) row.RuleLabel = label;
					}
					finally { refreshing = false; }
					row.Profile = ai.Profile;
					row.SizeText = CopyEngine.SizeLabel(ai.Size);
					row.Excluded = ai.Excluded;
					row.Watch = ai.Watch;
					row.PayoutGoal = GoalText(ai);
					row.BestDay = Money(ai.BestDay);
				}
				row.PayoutText = ai.Connected ? ai.PayoutStatus : "";
				row.Firm = CopyEngine.FirmName(ai);
				row.Role = ai.IsLeader ? "LEADER" : ai.Watch ? "watch" : "follower";
				row.RoleBrush = ai.IsLeader ? Blue : ai.Watch ? Amber : Green;
				row.Locked = ai.IsLocked;
				row.State = ai.State.ToString();
				row.Conn = "\u25CF";
				row.ConnBrush = !ai.Connected ? DimText : ai.PriceStale ? Amber : Green;
				bool live = ai.Connected;
				row.Position = live ? ai.PositionText : "";
				row.Qty = live && ai.OpenContracts > 0 ? (ai.OpenContracts / 10.0).ToString("0.#", CultureInfo.InvariantCulture) : "";
				row.Orders = live ? ai.WorkingOrders : 0;
				row.Unrealized = live && ai.OpenContracts > 0 ? MoneySigned(ai.Unrealized) : "";
				row.UnrealBrush = SignBrush(live && ai.OpenContracts > 0 ? ai.Unrealized : 0);
				row.DayPnl = live ? MoneySigned(ai.DayPnl) + (ai.DayStartApprox ? " ~" : "") : "";
				row.DayPnlBrush = SignBrush(live ? ai.DayPnl : 0);
				row.Value = live ? Money(ai.Value) : "";
				double start = ai.Rules != null ? ai.Rules.StartBalance : 0;
				row.FromStart = live && start > 0 ? MoneySigned(ai.Value - start) : "";
				row.LiqAt = live ? Money(ai.MinBalance) : "";
				row.DdRoom = live ? Money(ai.DrawdownRoom) : "";
				row.RoomBrush = live ? RoomBrushFor(ai) : Brushes.Transparent;
				row.Dd = live ? DdText(ai) : "";
				row.TargetBrush = !double.IsNaN(ai.TargetRoom) && ai.TargetRoom <= CopyEngine.WarnDollars ? Blue : LightText;
				row.CapBrush = double.IsNaN(ai.CapRoom) ? LightText : ai.CapRoom <= 0 ? Red : ai.CapRoom <= CopyEngine.WarnDollars ? Amber : LightText;
				row.TargetRoom = live ? Money(ai.TargetRoom) : "";
				row.CapRoom = live ? Money(ai.CapRoom) : "";
				row.Consistency = live ? ConsistencyText(ai) : "";
				row.Buffer = live ? MoneySigned(ai.BufferProgress) : "";
				row.Withdrawable = live ? Money(ai.Withdrawable) : "";
				row.Reason = ai.State + (ai.StateReason.Length > 0 ? " · " + ai.StateReason : "") + (ai.PriceStale ? " (stale price)" : "");
				row.StateBrush = StateBrushFor(ai);
				row.StripeBrush = Brushes.Transparent;		// v0.4.16: messages only under the Messages button, nothing on the rows
				row.CardsTip = null;
			}
			foreach (AccountRow stale in rows.Where(r => !r.IsGroup && !infos.Any(a => a.Name == r.Account)).ToList())
				rows.Remove(stale);

			// ---- firm rows and the Total row, below the accounts (a gap above the first one) ----
			bool firmShown = grid.Columns.Any(c => ColumnName(c) == "Firm" && c.Visibility == Visibility.Visible);
			var wantGroups = new List<AccountRow>();
			foreach (var g in infos.GroupBy(a => CopyEngine.FirmName(a) ?? "").OrderBy(g => g.Key))
			{
				AccountRow gr;
				if (!groupRows.TryGetValue(g.Key, out gr)) { gr = new AccountRow { IsGroup = true }; groupRows[g.Key] = gr; }
				FillGroup(gr, g.ToList(), g.Key.Length > 0 ? g.Key : "no firm", firmShown);
				gr.GapAbove = wantGroups.Count == 0;
				wantGroups.Add(gr);
			}
			FillGroup(totalRow, infos, "all firms", firmShown);
			var order = rows.Where(r => !r.IsGroup).OrderBy(r => r.Firm).ThenBy(r => r.Account).Concat(wantGroups).Concat(wantGroups.Count > 1 ? new[] { totalRow } : new AccountRow[0]).ToList();
			if (!rows.SequenceEqual(order))
			{
				rows.Clear();
				foreach (AccountRow r in order) rows.Add(r);
			}

			// ---- messages: the list under the Messages button and its count (v0.4.16: nothing else shows them) ----
			ShowCards(cards);

			// ---- footer ----
			TimeSpan flatToday = CopyEngine.EngineFlattenToday;
			TimeSpan toFlat = flatToday - DateTime.Now.TimeOfDay;
			string flat = (CopyEngine.IsEarlyCloseDay(DateTime.Now) ? "EARLY CLOSE today · " : "") + (toFlat > TimeSpan.Zero ? "flatten in " + toFlat.ToString(@"h\:mm\:ss") : "past flatten time");
			int connected = infos.Count(a => a.Connected && !a.Excluded);
			int alive = CopyEngine.EnginesAlive();
			footer.Text = "Engine v" + CopyEngine.Version + " · " + (alive == 1 ? "1 engine running" : alive + " ENGINES RUNNING: restart NinjaTrader to kill the old ones")
				+ " · " + connected + (CopyEngine.TestMode ? " Sim" : " live") + " account(s) · trading day " + CopyEngine.DayKeyFor(DateTime.Now)
				+ " · " + flat + " (" + flatToday.ToString(@"hh\:mm") + ", firms may differ)"
				+ " · hard stop " + (CopyEngine.HardStopPoints > 0 ? CopyEngine.HardStopPoints.ToString("0.##") + " pts" : "OFF") + ", ES needs " + Money(CopyEngine.MicroBackRoom) + " room, 2 contracts " + Money(CopyEngine.SecondContractRoom)
				+ (CopyEngine.StopDayAfterStop ? ", done after a stop" : "")
				+ (CopyEngine.DailyLossLimit > 0 ? ", daily loss " + Money(CopyEngine.DailyLossLimit) : "") + (CopyEngine.FloorArmProfit > 0 ? ", floor once up " + Money(CopyEngine.FloorArmProfit) : "")
				+ (CopyEngine.AllDoneOnStop ? ", one done = all done per firm" : "") + " · buffer stop at " + Money(CopyEngine.DrawdownBuffer);
			footer.Foreground = alive == 1 ? DimText : Red;

			// ---- log: last line in the footer, the drawer only while it is open ----
			List<string> tail = CopyEngine.LogTail();
			string lsig = tail.Count + ":" + (tail.Count > 0 ? tail[tail.Count - 1] : "");
			if (lsig != lastLogSig)
			{
				lastLogSig = lsig;
				lastLog.Text = tail.Count > 0 ? tail[tail.Count - 1] : "";
				if (logBox.Visibility == Visibility.Visible)
				{
					logBox.Text = string.Join(Environment.NewLine, tail);
					logBox.ScrollToEnd();
				}
			}

			// ---- column widths / order: saved a few seconds after they change ----
			if ((DateTime.Now - layoutSavedAt).TotalSeconds >= 5 && LayoutSig() != layoutSig) SaveLayout();
		}

		private static Brush SignBrush(double v) { return double.IsNaN(v) || v == 0 ? LightText : v > 0 ? Green : Red; }

		/// <summary>The Room / Liquidate at cell color: what is left above the drawdown buffer, as a share of the rule's drawdown.</summary>
		private static Brush RoomBrushFor(AccountInfo ai)
		{
			if (!ai.Connected || double.IsNaN(ai.DrawdownRoom)) return Brushes.Transparent;
			double buffer = ai.Firm == Firm.Brokerage ? 0 : CopyEngine.DrawdownBuffer;
			double above = ai.DrawdownRoom - buffer;
			if (above <= 0) return CellRed;
			double scale = ai.Rules != null && ai.Rules.MaxDrawdown > 0 ? ai.Rules.MaxDrawdown : Math.Max(1, CopyEngine.WarnDollars * 4);
			double f = above / scale;
			return f >= 0.5 ? CellGreen : f >= 0.25 ? CellAmber : CellBrown;
		}

		private static string DdText(AccountInfo ai)
		{
			RuleProfile r = ai.Rules;
			if (r == null || r.MaxDrawdown <= 0 || !ai.Connected) return "";
			if (r.DrawdownStopsAtStart && !double.IsNaN(ai.MinBalance) && Math.Abs(ai.MinBalance - (r.StartBalance + r.DrawdownLockAbove)) < 0.01) return "Locked";
			return r.DrawdownIntraday ? "Trail" : "EOD";
		}

		private static double SumOr(IEnumerable<double> xs, out bool any)
		{
			double t = 0; any = false;
			foreach (double x in xs) if (!double.IsNaN(x)) { t += x; any = true; }
			return t;
		}

		/// <summary>A firm row or the Total row: open size, orders and the money sums over its accounts. "TOTAL" in the
		/// Account column, the firm in the Firm column (or after TOTAL while that column is hidden), the count in the tooltip.</summary>
		private void FillGroup(AccountRow gr, List<AccountInfo> list, string label, bool firmShown)
		{
			bool any;
			var up = list.Where(a => a.Connected && !a.Excluded).ToList();
			gr.Account = firmShown ? "TOTAL" : "TOTAL  " + label;
			gr.Firm = firmShown ? label : "";
			gr.Conn = "";
			gr.ConnBrush = DimText;
			gr.Qty = up.Sum(a => a.OpenContracts) > 0 ? (up.Sum(a => a.OpenContracts) / 10.0).ToString("0.#", CultureInfo.InvariantCulture) : "";
			gr.Orders = up.Sum(a => a.WorkingOrders);
			double unr = SumOr(up.Where(a => a.OpenContracts > 0).Select(a => a.Unrealized), out any);
			gr.Unrealized = any ? MoneySigned(unr) : ""; gr.UnrealBrush = SignBrush(any ? unr : 0);
			double day = SumOr(up.Select(a => a.DayPnl), out any);
			gr.DayPnl = any ? MoneySigned(day) : ""; gr.DayPnlBrush = SignBrush(any ? day : 0);
			double val = SumOr(up.Select(a => a.Value), out any);
			gr.Value = any ? Money(val) : "";
			double fs = SumOr(up.Where(a => a.Rules != null && a.Rules.StartBalance > 0).Select(a => a.Value - a.Rules.StartBalance), out any);
			gr.FromStart = any ? MoneySigned(fs) : "";
			double wd = SumOr(up.Select(a => a.Withdrawable), out any);
			gr.Withdrawable = any ? Money(wd) : "";
			gr.StateBrush = GroupBack;
			gr.StripeBrush = Brushes.Transparent;
			gr.CardsTip = "Sum of the " + list.Count.ToString(CultureInfo.InvariantCulture) + (label == "all firms" ? " accounts of all firms" : " " + label + " account" + (list.Count == 1 ? "" : "s")) + " above";
			gr.Role = ""; gr.Position = ""; gr.Dd = ""; gr.Consistency = ""; gr.Reason = "";
		}

		private static Brush StateBrushFor(AccountInfo ai)
		{
			switch (ai.State)
			{
				case AccountState.Locked:		return new SolidColorBrush(Color.FromArgb(0x55, 0xE5, 0x48, 0x4D));
				case AccountState.Micro:		return new SolidColorBrush(Color.FromArgb(0x55, 0x9B, 0x6B, 0xE0));
				case AccountState.Paused:		return new SolidColorBrush(Color.FromArgb(0x35, 0xE6, 0xA2, 0x3C));
				case AccountState.Copying:		return ai.IsLeader ? new SolidColorBrush(Color.FromArgb(0x40, 0x4A, 0x90, 0xE2)) : new SolidColorBrush(Color.FromArgb(0x30, 0x3F, 0xB9, 0x50));
				case AccountState.Drifting:		return new SolidColorBrush(Color.FromArgb(0x55, 0xE6, 0xA2, 0x3C));
				case AccountState.Unreachable:	return new SolidColorBrush(Color.FromArgb(0x55, 0x80, 0x80, 0x80));
				case AccountState.Excluded:		return new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80));
				default:
					if (ai.PriceStale) return new SolidColorBrush(Color.FromArgb(0x40, 0xE6, 0xA2, 0x3C));
					return ai.IsLeader ? new SolidColorBrush(Color.FromArgb(0x40, 0x4A, 0x90, 0xE2)) : Brushes.Transparent;
			}
		}

		/// <summary>v0.4.16: fills the Messages list (rebuilt only when it changed) and the button's count and color.</summary>
		private void ShowCards(List<Card> cards)
		{
			shownCards = cards;
			string sig = string.Join("|", cards.Select(c => c.Id + ":" + c.Detail.Length));
			if (sig != lastCardsSig)
			{
				lastCardsSig = sig;
				cardsPanel.Children.Clear();
				if (cards.Count == 0) cardsPanel.Children.Add(new TextBlock { Text = "No messages.", Foreground = DimText, Margin = new Thickness(4) });
				foreach (Card c in cards)
					cardsPanel.Children.Add(BuildCard(c));
			}
			bell.Content = cards.Count > 0 ? "Messages " + cards.Count : "Messages";
			bell.Foreground = cards.Count == 0 ? DimText : cards.Any(c => c.Severity == CardSeverity.Critical) ? Red : cards.Any(c => c.Severity == CardSeverity.Warning) ? Amber : Blue;
		}

		/// <summary>v0.4.16: Dismiss / Clear all: gone from the list at once; the engine is told on a worker thread, where
		/// waiting for it (busy with a tick or an order) never holds up the window.</summary>
		private void DismissCards(int[] ids)
		{
			if (ids == null || ids.Length == 0) return;
			foreach (int id in ids) dismissedCards.Add(id);
			ShowCards(shownCards.Where(c => !dismissedCards.Contains(c.Id)).ToList());
			System.Threading.ThreadPool.QueueUserWorkItem(_ =>
			{
				try { CopyEngine.AcknowledgeMany(ids); }
				catch (Exception ex) { CopyEngine.Log("clear messages: " + ex.Message); }
			});
		}

		private void ClearAllCards()
		{
			DismissCards(shownCards.Select(c => c.Id).ToArray());
		}

		/// <summary>v0.4.16: the Blown check box. One click: the row leaves at once and the engine takes the account off on a
		/// worker thread. Asks first only for the leader, or an account that still holds a position or orders.</summary>
		private void OnBlownClick(object sender, RoutedEventArgs e)
		{
			var box = sender as CheckBox;
			var r = box != null ? box.DataContext as AccountRow : null;
			if (r == null || r.IsGroup) return;
			if (box.IsChecked != true) { box.IsChecked = false; return; }		// only ticking acts here; undo is under Settings
			bool hasPos = !string.IsNullOrEmpty(r.Position);
			string why = r.Role == "LEADER" ? "It is your LEADER: nothing is copied while it is off." : "";
			if (hasPos || r.Orders > 0)
				why += (why.Length > 0 ? "\n\n" : "") + "It still has " + (hasPos ? "a position (" + r.Position + ")" : "") + (hasPos && r.Orders > 0 ? " and " : "")
					+ (r.Orders > 0 ? r.Orders + " working order(s)" : "") + ". The copy trader will never touch it again, so close it yourself.";
			if (why.Length > 0 && MessageBox.Show("Mark " + r.Account + " blown?\n\n" + why, "Blown", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
			{
				box.IsChecked = false;
				return;
			}
			string name = r.Account;
			blownNow.Add(name);
			// off the grid on the next pass (not inside the click); a grid edit still open would refuse the removal, so commit it
			Dispatcher.BeginInvoke(new Action(() =>
			{
				try { grid.CommitEdit(DataGridEditingUnit.Row, true); rows.Remove(r); }
				catch { }		// the next refresh drops it anyway (blownNow)
			}));
			System.Threading.ThreadPool.QueueUserWorkItem(_ =>
			{
				try { CopyEngine.SetBlown(name, true); }
				catch (Exception ex) { CopyEngine.Log("blown " + name + ": " + ex.Message); }
			});
		}

		private UIElement BuildCard(Card c)
		{
			Brush edge = c.Severity == CardSeverity.Critical ? Red : c.Severity == CardSeverity.Warning ? Amber : Blue;
			var border = new Border
			{
				Background = DarkBack,
				BorderBrush = edge,
				BorderThickness = new Thickness(4, 0, 0, 0),
				CornerRadius = new CornerRadius(3),
				Padding = new Thickness(10, 8, 10, 8),
				Margin = new Thickness(0, 0, 0, 8)
			};
			var stack = new StackPanel();
			stack.Children.Add(new TextBlock { Text = c.Title, FontWeight = FontWeights.Bold, Foreground = LightText, TextWrapping = TextWrapping.Wrap });
			stack.Children.Add(new TextBlock { Text = c.Detail, Foreground = LightText, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 3) });
			stack.Children.Add(new TextBlock { Text = c.Time.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + (c.Account.Length > 0 ? "  " + c.Account : ""), Foreground = DimText });
			int id = c.Id;
			var buttons = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
			if (c.Actions != null)
				foreach (string action in c.Actions)
				{
					string a = action;
					var b = new Button { Content = a, Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 6, 0), FontWeight = FontWeights.SemiBold };
					b.Click += (o, e) => { CopyEngine.CardAction(id, a); RefreshUi(); };
					buttons.Children.Add(b);
				}
			var ack = new Button { Content = c.Actions != null ? "Later" : c.Sticky ? "Acknowledge" : "Dismiss", Padding = new Thickness(10, 2, 10, 2) };
			ack.Click += (o, e) => DismissCards(new[] { id });		// v0.4.16: gone at once
			buttons.Children.Add(ack);
			stack.Children.Add(buttons);
			border.Child = stack;
			return border;
		}
	}
}
