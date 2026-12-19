// ============================================================================
//  MicroTradeFlags  —  v1.4.1 (2026-12-15)
//  v1.4.1: the next add label sits at the LEFT edge (the line runs from it to the right), away from the bars printing
//  now, and everything this indicator draws is on top of the candles (SetZOrder, like BreakevenArrows): the trader's
//  screenshot showed the newest bar covering the label ("it needs to be OVER the candles not under them so its visible").
//  v1.4.0: the NEXT ADD LEVEL. While the Chart Trader account holds a micro (MES) position, a thin dotted line and a small
//  white-on-black label "next add 6973.00 or lower" (short: "or higher") at the price where the copy trader's 15-point
//  spacing rule (EvansCopyTrader v0.4.19, rule 11) allows the next add against the trade. Drawn on the MES chart and on
//  its full-size (ES) chart; nothing when flat, at the size limit, or when the level is off screen. The trader: "i need
//  like a subtle way to know where the next 15 point scale is on the chart". Needs EvansCopyTrader v0.4.19 (same compile).
//  Also v1.4.0 (same day, the copy trader's rules 13 and 14): a white-on-black "COOL-DOWN · no new trades until 11:56"
//  notice at the top while the cool-down after a losing trade runs, and the breakeven exit order's flag reads
//  "Breakeven exit 2 MES" on the full-size chart. Rule 15: the copy trader's hard stop at or past the position's
//  breakeven reads "Breakeven stop 2 MES".
//  v1.3.2: on a MICRO chart (MES) too, Buy Mkt / Sell Mkt / Buy Ask / Buy Bid / Sell Ask / Sell Bid are checked by
//  the copy trader's risk rules BEFORE they go out (the 10-point scale-in spacing included). Before, only a full-size
//  chart checked, so on the MES chart an add inside the spacing went out, filled, and was trimmed at market.
//  v1.3.1: Close on a micros-only account says so when the copy trader could not close the micro (EvansCopyTrader
//  v0.4.1: the engine was busy, or the close failed). NinjaTrader's own Close still runs for the full size.
//  v1.3.0: the copy trader's RISK RULES (EvansCopyTrader v0.3.0) on every account, micros only or not: Buy Mkt /
//  Sell Mkt that would add to a losing trade, go past the size limit, or open on a locked account (done for the
//  day after a stop) is never sent; a message says why. (Limit and stop orders are judged by the copy trader when
//  the broker accepts them; hotkeys and the DOM are trimmed after the fill.)
//  For a full-size chart (ES, NQ, YM, RTY, CL, GC ...): the Chart Trader account's position and
//  working orders in the matching MICRO (MES on an ES chart), as flags at their own prices, so a
//  micro trade can be run from the full-size chart. Made for EvansCopyTrader's micros-only mode:
//  at the drawdown buffer an account trades MES instead of ES, and the trader stays on the ES chart.
//   - Position: a dashed line at the micro's average fill price and a flag "Long 2 MES  +$37.50"
//     in the direction's color (P&L at the micro's last price, or the chart's if it has none).
//   - Working orders: a dotted line and a flag "x  Sell stop 2 MES" at the order's price, colored
//     by type (limit, stop, other). Drag a flag to move the order; click its x to cancel it, the
//     same as Chart Trader's own flags.
//   - A flag whose price is off screen sits at the top or bottom edge with an arrow (not draggable).
//   - Banner at the top while EvansCopyTrader has the account on micros only: the room, and the
//     room that brings full size back.
//  v1.1.0: while the account is micros only (EvansCopyTrader v0.2.8), Chart Trader's Buy Mkt and
//  Sell Mkt send the MICRO at market instead (the full-size order never goes out), and Close also
//  closes the micro. Limit and stop orders placed from Chart Trader are converted by the copy
//  trader (cancelled and re-sent as MES at the same price). A leader's MES orders are copied to the
//  followers in their own size. Chart Trader's other buttons (Rev, Buy/Sell Ask/Bid) are not caught:
//  what they fill in ES is swapped for MES by the copy trader at market (a round trip in ES).
//  v1.2.0: the position flag sits in the middle of the chart (user, 2026-11-13), its dashed line on
//  both sides; working-order flags stay at the right edge. "Position flag in the middle" turns it off.
//  v1.2.1: FAIL CLOSED. On 2026-11-13 07:52 a Buy 1 ES Market went out on a micros-only account and the
//  copy trader had to swap it (a round trip in ES). Now, on a micros-only account, Chart Trader never
//  sends the full size: Buy/Sell Mkt send the micro or nothing (quantity not read, the copy trader
//  refusing, or a copy trader rebuilt since the chart loaded = blocked with a message); Buy/Sell
//  Ask/Bid and Rev are blocked with a message. Hotkeys and other windows (DOM) are not caught: the
//  copy trader's swap stays as the last safety net.
//  v1.2.2: also blocked while this chart's copy trader build is NOT RUNNING (EvansCopyTrader v0.2.13
//  IsRunning). The micros-only list lives in the build a chart loaded; after a compile, a chart
//  refreshed with F5 before the new engine started read an EMPTY list and let ES through (the likely
//  path of the 2026-11-13 07:52 leak, three minutes after a recompile). The copy trader now starts
//  with NinjaTrader and after every compile, so this should only show if it failed to start.
// ============================================================================

#region Using declarations
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Xml.Serialization;
using NinjaTrader.Cbi;
using NinjaTrader.Gui;
using NinjaTrader.Gui.Chart;
using NinjaTrader.NinjaScript;
using NinjaTrader.NinjaScript.AddOns;
#endregion

namespace NinjaTrader.NinjaScript.Indicators.Evan
{
	[CategoryOrder("Flags", 1)]
	[CategoryOrder("Account", 2)]
	public class MicroTradeFlags : Indicator
	{
		public const string Version = "1.4.0";

		// Full-size product -> its micro, where both trade at the same price (EvansCopyTrader's conversion list).
		private static readonly Dictionary<string, string> MicroFor = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
		{
			{ "ES", "MES" }, { "NQ", "MNQ" }, { "YM", "MYM" }, { "RTY", "M2K" }, { "CL", "MCL" }, { "GC", "MGC" }, { "SI", "SIL" }, { "HG", "MHG" },
			{ "NG", "MNG" }, { "6E", "M6E" }, { "6A", "M6A" }, { "6B", "M6B" }, { "BTC", "MBT" }, { "ETH", "MET" }
		};

		private struct Flag
		{
			public double							Price;
			public string							Text;
			public System.Windows.Media.Brush		Brush;
			public bool								IsPosition;
			public Order							Order;		// null for the position
		}

		// A drawn order flag, for the mouse: the whole flag (drag) and its x (cancel). Device pixels.
		private struct Hit
		{
			public SharpDX.RectangleF				Rect, Cancel;
			public Order							Order;
		}

		private readonly List<Account>				subscribed = new List<Account>();
		private readonly List<SharpDX.RectangleF>	placed = new List<SharpDX.RectangleF>();
		private readonly List<Hit>					hits = new List<Hit>();
		private volatile bool						dead;
		private volatile string						activeAccountName = string.Empty;
		private Account								activeAccount;
		private DateTime							lastAccountCheck = DateTime.MinValue;
		private float								dpiScale = 1f;
		private SharpDX.DirectWrite.TextFormat		textFormat, bannerFormat, nextAddFormat;
		private float								textFormatSize, nextAddFormatSize;
		private SharpDX.Direct2D1.StrokeStyle		dashStyle, dotStyle;

		// mouse (UI thread only)
		private ChartControl						mouseControl;
		private ChartScale							lastScale;
		private Order								dragOrder;
		private double								dragPrice = double.NaN;

		// Chart Trader buttons caught while the account is micros only (UI thread only)
		private readonly Dictionary<System.Windows.Controls.Button, string> hookedButtons = new Dictionary<System.Windows.Controls.Button, string>();
		private FrameworkElement					quantityControl;
		private DateTime							lastHookTry = DateTime.MinValue;
		private bool								hookReported;

		protected override void OnStateChange()
		{
			if (State == State.SetDefaults)
			{
				Description					= "v" + Version + " — On a full-size chart (ES): flags for the Chart Trader account's position and working orders in the micro (MES) at their own prices (drag to move, x to cancel), and, while EvansCopyTrader has the account on micros only, Buy Mkt / Sell Mkt / Close go to MES.";
				Name						= "MicroTradeFlags";
				Calculate					= Calculate.OnPriceChange;
				IsOverlay					= true;
				DisplayInDataBox			= false;
				DrawOnPricePanel			= true;
				PaintPriceMarkers			= false;
				IsSuspendedWhileInactive	= true;

				LongBrush					= System.Windows.Media.Brushes.ForestGreen;
				ShortBrush					= System.Windows.Media.Brushes.Firebrick;
				LimitBrush					= System.Windows.Media.Brushes.DeepSkyBlue;
				StopBrush					= System.Windows.Media.Brushes.HotPink;
				OtherOrderBrush				= System.Windows.Media.Brushes.Violet;
				BannerBrush					= System.Windows.Media.Brushes.BlueViolet;
				FlagFontSize				= 11;
				ShowLines					= true;
				PositionFlagCentered		= true;
				ShowBanner					= true;
				InteractiveFlags			= true;
				RouteChartTraderToMicro		= true;
				FollowChartTraderAccount	= true;
				AccountName					= string.Empty;
				ShowNextAdd					= true;
				NextAddBrush				= System.Windows.Media.Brushes.Gray;
				NextAddFontSize				= 16;
				ShowCoolDown				= true;
			}
			else if (State == State.DataLoaded)
			{
				Subscribe();
			}
			else if (State == State.Historical)
			{
				ChartControl cc = ChartControl;
				if (cc != null)
					cc.Dispatcher.InvokeAsync(() =>
					{
						// v1.4.1: drawn over the candles, so a bar never hides a label
						if (State < State.Terminated)
							SetZOrder(int.MaxValue);
						HookMouse(cc);
					});
			}
			else if (State == State.Terminated)
			{
				// Synchronous first: on a chart reload NinjaTrader can terminate with ChartControl already gone.
				dead = true;
				Unsubscribe();
				DisposeDx();
				ChartControl cc = mouseControl;
				if (cc != null)
					cc.Dispatcher.InvokeAsync(() => UnhookUi());
			}
		}

		public override string DisplayName => State == State.SetDefaults ? Name : string.Empty;

		protected override void OnBarUpdate()
		{
		}

		public override void OnRenderTargetChanged()
		{
			DisposeDx();
		}

		#region Account events

		private void Subscribe()
		{
			lock (Account.All)
				foreach (Account acct in Account.All)
					Hook(acct);
		}

		private void Hook(Account acct)
		{
			if (acct == null || acct.Name == "Backtest" || acct.Name == "Playback" || subscribed.Contains(acct))
				return;
			acct.PositionUpdate += OnPositionUpdate;
			acct.OrderUpdate += OnOrderUpdate;
			subscribed.Add(acct);
		}

		private void Unsubscribe()
		{
			foreach (Account acct in subscribed)
			{
				try
				{
					acct.PositionUpdate -= OnPositionUpdate;
					acct.OrderUpdate -= OnOrderUpdate;
				}
				catch { }
			}
			subscribed.Clear();
		}

		private void OnPositionUpdate(object sender, PositionEventArgs e)
		{
			if (!dead && e.Position != null && e.Position.Account != null && e.Position.Account.Name == activeAccountName)
				Repaint();
		}

		private void OnOrderUpdate(object sender, OrderEventArgs e)
		{
			if (!dead && e.Order != null && e.Order.Account != null && e.Order.Account.Name == activeAccountName)
				Repaint();
		}

		private void Repaint()
		{
			ChartControl chartControl = ChartControl;
			if (chartControl != null)
				chartControl.Dispatcher.InvokeAsync(() => { if (!dead) chartControl.InvalidateVisual(); });
		}

		// Which account: Chart Trader's selection (when following it), else Account Name. Checked twice a second.
		private void UpdateActiveAccount(bool now)
		{
			if (!now && (DateTime.Now - lastAccountCheck).TotalMilliseconds < 500)
				return;
			lastAccountCheck = DateTime.Now;

			Account found = null;
			if (FollowChartTraderAccount)
				found = GetChartTraderAccount();
			else if (!string.IsNullOrWhiteSpace(AccountName))
			{
				string name = AccountName.Trim();
				lock (Account.All)
					found = Account.All.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
			}
			if (found != null)
				Hook(found);		// an account whose connection came up after the chart loaded
			activeAccount = found;
			activeAccountName = found != null ? found.Name : string.Empty;
		}

		private object GetChartTrader()
		{
			if (ChartControl == null)
				return null;
			PropertyInfo ownerProp = ChartControl.GetType().GetProperty("OwnerChart", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			object chart = ownerProp != null ? ownerProp.GetValue(ChartControl) : null;
			if (chart == null)
				return null;
			PropertyInfo ctProp = chart.GetType().GetProperty("ChartTrader", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			return ctProp != null ? ctProp.GetValue(chart) : null;
		}

		private Account GetChartTraderAccount()
		{
			try
			{
				object ct = GetChartTrader();
				if (ct == null)
					return null;
				PropertyInfo acctProp = ct.GetType().GetProperty("Account", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				return acctProp != null ? acctProp.GetValue(ct) as Account : null;
			}
			catch { return null; }
		}

		#endregion

		#region Chart Trader buttons (micros only)

		// Finds Chart Trader's Buy Mkt / Sell Mkt / Close buttons and its quantity box, by their text (and automation names),
		// and listens to them. Retried every 3 s from OnRender until both market buttons are found (Chart Trader can be
		// hidden at first). Nothing is changed in Chart Trader: a click goes through as usual unless the account is micros only.
		private void HookChartTrader()
		{
			if (!RouteChartTraderToMicro || dead || ChartControl == null)
				return;
			if (hookedButtons.ContainsValue("buy") && hookedButtons.ContainsValue("sell"))
				return;
			if ((DateTime.Now - lastHookTry).TotalSeconds < 3)
				return;
			lastHookTry = DateTime.Now;
			try
			{
				DependencyObject root = GetChartTrader() as DependencyObject;
				if (root == null)
					return;
				foreach (DependencyObject d in Descendants(root))
				{
					var b = d as System.Windows.Controls.Button;
					if (b != null)
					{
						string kind = ButtonKind(b);
						if (kind != null && !hookedButtons.ContainsKey(b))
						{
							b.PreviewMouseLeftButtonDown += OnChartTraderButton;
							hookedButtons[b] = kind;
						}
						continue;
					}
					if (quantityControl == null && d.GetType().Name == "QuantityUpDown")
						quantityControl = d as FrameworkElement;
				}
				if (!hookReported && hookedButtons.ContainsValue("buy") && hookedButtons.ContainsValue("sell"))
				{
					hookReported = true;
					Print(Name + " v" + Version + ": Chart Trader's " + string.Join(", ", hookedButtons.Values.Distinct()) + " go to the micro while the account is micros only"
						+ (quantityControl == null ? " (quantity box NOT found: market buttons will go through in full size and be swapped)" : ""));
				}
			}
			catch (Exception ex) { Print(Name + ": Chart Trader not hooked: " + ex.Message); }
		}

		private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
		{
			var stack = new Stack<DependencyObject>();
			stack.Push(root);
			while (stack.Count > 0)
			{
				DependencyObject d = stack.Pop();
				yield return d;
				int n = 0;
				try { n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(d); } catch { }
				for (int i = 0; i < n; i++)
					stack.Push(System.Windows.Media.VisualTreeHelper.GetChild(d, i));
			}
		}

		private static string ButtonKind(System.Windows.Controls.Button b)
		{
			string id = ((b.Name ?? string.Empty) + " " + (System.Windows.Automation.AutomationProperties.GetAutomationId(b) ?? string.Empty)).ToLowerInvariant();
			string text = b.Content as string;
			var tb = b.Content as System.Windows.Controls.TextBlock;
			if (text == null && tb != null)
				text = tb.Text;
			text = new string((text ?? string.Empty).Where(char.IsLetter).ToArray()).ToLowerInvariant();
			if (text == "buymkt" || id.Contains("buymarket")) return "buy";
			if (text == "sellmkt" || id.Contains("sellmarket")) return "sell";
			if (text == "close" || id.Contains("closebutton")) return "close";
			// v1.2.1: the other order buttons would send the full size too; on a micros-only account they are blocked
			if (text == "buyask" || text == "buybid" || text == "sellask" || text == "sellbid" || text == "rev" || text == "reverse") return "block:" + text;
			return null;
		}

		// v1.3.2: the side of a Chart Trader button that sends an order (false for Close and Rev, which the copy trader judges)
		private static bool ChartTraderSide(string kind, out bool buy)
		{
			buy = kind == "buy" || kind == "block:buyask" || kind == "block:buybid";
			return buy || kind == "sell" || kind == "block:sellask" || kind == "block:sellbid";
		}

		// Printed and shown in a message box (after the click is finished), so a blocked order is never silent.
		private void Refuse(string message)
		{
			Refuse(message, "Micros only: order blocked");
		}

		private void Refuse(string message, string title)
		{
			Print(Name + " v" + Version + ": " + message.Replace("\n\n", " "));
			ChartControl cc = ChartControl;
			if (cc != null)
				cc.Dispatcher.BeginInvoke(new Action(() => MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Warning)));
		}

		private static string ButtonLabel(string letters)
		{
			switch (letters)
			{
				case "buyask": return "Buy Ask";
				case "buybid": return "Buy Bid";
				case "sellask": return "Sell Ask";
				case "sellbid": return "Sell Bid";
				default: return "Rev";
			}
		}

		private int ChartTraderQuantity()
		{
			try
			{
				if (quantityControl == null)
					return 0;
				PropertyInfo p = quantityControl.GetType().GetProperty("Value", BindingFlags.Instance | BindingFlags.Public);
				object v = p != null ? p.GetValue(quantityControl) : null;
				return v != null ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : 0;
			}
			catch { return 0; }
		}

		private void OnChartTraderButton(object sender, MouseButtonEventArgs e)
		{
			if (dead || Instrument == null || !RouteChartTraderToMicro)
				return;
			var b = sender as System.Windows.Controls.Button;
			string kind;
			if (b == null || !hookedButtons.TryGetValue(b, out kind))
				return;
			// v1.2.1 FAIL CLOSED (user, 2026-11-13: "not letting it through"): on a micros-only account a full-size order never
			// leaves Chart Trader. If the micro cannot be sent for any reason, NOTHING is sent and a message says why. Before,
			// every doubt (quantity not read, the copy trader refusing, a rebuilt copy trader) let the ES order through for the
			// copy trader to swap afterwards (a round trip in ES).
			string full = Instrument.MasterInstrument.Name;
			try
			{
				UpdateActiveAccount(true);
				Account acct = activeAccount;
				double room;
				if (acct == null)
					return;		// no account: Chart Trader as usual
				if (!MicroFor.ContainsKey(full))
				{
					// v1.3.2: a micro chart (MES) or any other non-full-size chart: Chart Trader sends its own order, but one that
					// opens or adds is checked by the risk rules first (the trader, 2026-12-09: a Buy Mkt inside the 10-point
					// scale-in spacing went out, filled and was closed again at market; "refuse ... and just reject"). An exit
					// always goes. If the copy trader isn't running, Chart Trader as usual.
					bool sideBuy;
					if (CopyEngine.IsRunning && ChartTraderSide(kind, out sideBuy))
					{
						int q = ChartTraderQuantity();
						string risk = CopyEngine.RiskCheck(acct.Name, Instrument, sideBuy, q < 1 ? 1 : q);
						if (risk.Length > 0)
						{
							e.Handled = true;
							Refuse("Not sent: " + risk + "\n\nThat's one of your risk rules. No order was sent.", "Risk rules: order blocked");
						}
					}
					return;
				}
				bool microOnly = CopyEngine.MicroOnlyRoom(acct.Name, out room);
				if (CopyEngine.IsSuperseded)
				{
					// this chart still runs a copy trader build from before the last compile: its micros-only list is frozen
					if (microOnly && kind != "close")
					{
						e.Handled = true;
						Refuse("The copy trader was rebuilt since this chart loaded, so this chart can't send the micro. Press F5 on this chart, then try again.\n\nNo order was sent.");
					}
					return;
				}
				if (!CopyEngine.IsRunning)
				{
					// this build's copy trader is not running, so its micros-only list is empty: unknown is not "full size OK"
					if (kind != "close")
					{
						e.Handled = true;
						Refuse("The copy trader isn't running for this chart, so it can't tell whether " + acct.Name + " is micros only.\n\nOpen Control Center > New > EvansCopyTrader (or restart NinjaTrader), wait a second, then try again.\n\nNo order was sent.");
					}
					return;
				}
				if (!microOnly)
				{
					// v1.3.0: not micros only, so Chart Trader sends its own order, unless the risk rules refuse it
					// (v1.3.2: Buy/Sell Ask/Bid checked too)
					bool fullBuy;
					if (ChartTraderSide(kind, out fullBuy))
					{
						int q = ChartTraderQuantity();
						string risk = CopyEngine.RiskCheck(acct.Name, Instrument, fullBuy, q < 1 ? 1 : q);
						if (risk.Length > 0)
						{
							e.Handled = true;
							Refuse("Not sent: " + risk + "\n\nThat's one of your risk rules. No order was sent.", "Risk rules: order blocked");
						}
					}
					return;
				}
				if (kind == "close")
				{
					// NinjaTrader's own Close still runs for the full size; v1.3.1: say so if the micro was not closed
					string closeErr = CopyEngine.MicroClose(acct.Name, Instrument);
					if (closeErr.Length > 0)
						Refuse("The " + MicroFor[full] + " was NOT closed: " + closeErr + ".\n\nPress Close again, or close the " + MicroFor[full] + " from a " + MicroFor[full] + " chart or the Positions tab.", "Micro not closed");
					return;
				}
				if (kind.StartsWith("block:"))
				{
					e.Handled = true;
					Refuse(ButtonLabel(kind.Substring(6)) + " is blocked while " + acct.Name + " is micros only: it would send " + full + ".\n\nUse Buy Mkt / Sell Mkt (they send the micro), or place a limit or stop order (converted to the micro).\n\nNo order was sent.");
					return;
				}
				e.Handled = true;		// from here on the full-size order never goes out
				int qty = ChartTraderQuantity();
				if (qty < 1)
				{
					Refuse("Chart Trader's quantity could not be read, so no order was sent (it would have gone out as " + full + ").\n\nPlace a limit or stop order instead, or trade from a " + MicroFor[full] + " chart.");
					return;
				}
				string err = CopyEngine.MicroMarket(acct.Name, Instrument, kind == "buy", qty);
				if (err.Length > 0)
					Refuse("The " + MicroFor[full] + " order was not sent (" + err + ").\n\nNo " + full + " order was sent either.");
			}
			catch (Exception ex)
			{
				e.Handled = true;
				Refuse("Error while sending the micro: " + ex.Message + "\n\nNo order was sent.");
			}
		}

		#endregion

		#region Mouse (drag a micro order flag to move it, click its x to cancel it)

		private void HookMouse(ChartControl cc)
		{
			if (dead || cc == null || mouseControl != null)
				return;
			mouseControl = cc;
			cc.PreviewMouseLeftButtonDown += OnMouseDown;
			cc.PreviewMouseMove += OnMouseMove;
			cc.PreviewMouseLeftButtonUp += OnMouseUp;
			cc.LostMouseCapture += OnLostCapture;
		}

		private void UnhookUi()
		{
			ChartControl cc = mouseControl;
			if (cc != null)
			{
				try
				{
					cc.PreviewMouseLeftButtonDown -= OnMouseDown;
					cc.PreviewMouseMove -= OnMouseMove;
					cc.PreviewMouseLeftButtonUp -= OnMouseUp;
					cc.LostMouseCapture -= OnLostCapture;
				}
				catch { }
				mouseControl = null;
			}
			foreach (System.Windows.Controls.Button b in hookedButtons.Keys.ToList())
				try { b.PreviewMouseLeftButtonDown -= OnChartTraderButton; } catch { }
			hookedButtons.Clear();
		}

		private SharpDX.Vector2 DevicePoint(MouseEventArgs e)
		{
			System.Windows.Point p = e.GetPosition(mouseControl);
			return new SharpDX.Vector2((float)(p.X * dpiScale), (float)(p.Y * dpiScale));
		}

		private static bool Inside(SharpDX.RectangleF r, SharpDX.Vector2 p)
		{
			return p.X >= r.Left && p.X <= r.Right && p.Y >= r.Top && p.Y <= r.Bottom;
		}

		private void OnMouseDown(object sender, MouseButtonEventArgs e)
		{
			if (dead || !InteractiveFlags || mouseControl == null || hits.Count == 0)
				return;
			try
			{
				SharpDX.Vector2 p = DevicePoint(e);
				for (int i = hits.Count - 1; i >= 0; i--)
				{
					Hit h = hits[i];
					if (!Inside(h.Rect, p))
						continue;
					e.Handled = true;
					if (Inside(h.Cancel, p))
					{
						h.Order.Account.Cancel(new[] { h.Order });
						return;
					}
					dragOrder = h.Order;
					dragPrice = FlagPrice(h.Order);
					mouseControl.CaptureMouse();
					return;
				}
			}
			catch (Exception ex) { Print(Name + ": " + ex.Message); }
		}

		private void OnMouseMove(object sender, MouseEventArgs e)
		{
			if (dead || dragOrder == null || lastScale == null)
				return;
			e.Handled = true;
			double price = dragOrder.Instrument.MasterInstrument.RoundToTickSize(lastScale.GetValueByY(DevicePoint(e).Y));
			if (Math.Abs(price - dragPrice) > 1e-9)
			{
				dragPrice = price;
				mouseControl.InvalidateVisual();
			}
		}

		private void OnMouseUp(object sender, MouseButtonEventArgs e)
		{
			if (dead || dragOrder == null)
				return;
			e.Handled = true;
			Order o = dragOrder;
			double price = dragPrice;
			dragOrder = null;
			dragPrice = double.NaN;
			try { mouseControl.ReleaseMouseCapture(); } catch { }
			try
			{
				double from = FlagPrice(o);
				if (!double.IsNaN(price) && price > 0 && Math.Abs(price - from) > o.Instrument.MasterInstrument.TickSize / 2)
					MoveOrder(o, price, from);
			}
			catch (Exception ex) { Print(Name + ": move failed: " + ex.Message); }
			mouseControl.InvalidateVisual();
		}

		private void OnLostCapture(object sender, MouseEventArgs e)
		{
			if (dragOrder == null)
				return;
			dragOrder = null;
			dragPrice = double.NaN;
			if (mouseControl != null)
				mouseControl.InvalidateVisual();
		}

		// The price a flag sits at: the stop for stop orders, else the limit.
		private static double FlagPrice(Order o)
		{
			switch (o.OrderType)
			{
				case OrderType.Limit:		return o.LimitPrice;
				case OrderType.StopMarket:
				case OrderType.StopLimit:	return o.StopPrice;
				default:					return o.StopPrice > 0 ? o.StopPrice : o.LimitPrice;
			}
		}

		// Moves the order the way dragging a Chart Trader flag does (a stop limit keeps its limit offset).
		private static void MoveOrder(Order o, double price, double from)
		{
			double limit = o.LimitPrice, stop = o.StopPrice;
			switch (o.OrderType)
			{
				case OrderType.Limit:		limit = price; break;
				case OrderType.StopMarket:	stop = price; break;
				case OrderType.StopLimit:	stop = price; limit = o.Instrument.MasterInstrument.RoundToTickSize(o.LimitPrice + (price - from)); break;
				default:					if (o.StopPrice > 0) stop = price; else limit = price; break;
			}
			o.LimitPriceChanged = limit;
			o.StopPriceChanged = stop;
			o.QuantityChanged = o.Quantity;
			o.Account.Change(new[] { o });
		}

		#endregion

		#region Flags

		private List<Flag> Collect(Account acct, string micro)
		{
			var flags = new List<Flag>();

			List<Position> positions;
			lock (acct.Positions)
				positions = acct.Positions.Where(p => p.MarketPosition != MarketPosition.Flat && IsProduct(p.Instrument, micro)).ToList();
			foreach (Position p in positions)
			{
				bool isLong = p.MarketPosition == MarketPosition.Long;
				string pnl = string.Empty;
				double last = LastPrice(p.Instrument);
				if (!double.IsNaN(last))
				{
					double v = p.GetUnrealizedProfitLoss(PerformanceUnit.Currency, last);
					pnl = "  " + (v >= 0 ? "+" : "-") + "$" + Math.Abs(v).ToString("N2", CultureInfo.InvariantCulture);
				}
				flags.Add(new Flag
				{
					Price		= p.AveragePrice,
					Text		= (isLong ? "Long " : "Short ") + p.Quantity + " " + micro + pnl,
					Brush		= isLong ? LongBrush : ShortBrush,
					IsPosition	= true
				});
			}

			List<Order> orders;
			lock (acct.Orders)
				orders = acct.Orders.Where(o => IsLive(o) && o.OrderType != OrderType.Market && IsProduct(o.Instrument, micro)).ToList();
			foreach (Order o in orders)
			{
				string kind;
				System.Windows.Media.Brush brush;
				switch (o.OrderType)
				{
					case OrderType.Limit:		kind = "limit"; brush = LimitBrush; break;
					case OrderType.StopMarket:	kind = "stop"; brush = StopBrush; break;
					case OrderType.StopLimit:	kind = "stop limit"; brush = OtherOrderBrush; break;
					default:					kind = o.OrderType.ToString(); brush = OtherOrderBrush; break;	// MIT
				}
				double price = FlagPrice(o);
				if (price <= 0)
					continue;
				bool buy = o.OrderAction == OrderAction.Buy || o.OrderAction == OrderAction.BuyToCover;
				// v1.4.0: EvansCopyTrader's hard stop at or past the position's breakeven (rule 15, or dragged there)
				Position held = positions.FirstOrDefault(pp => pp.Instrument.FullName == o.Instrument.FullName);
				bool stopAtBe = o.Name == "HardStop" && held != null && o.OrderType == OrderType.StopMarket
					&& (held.MarketPosition == MarketPosition.Long ? !buy && price >= held.AveragePrice - 1e-9 : buy && price <= held.AveragePrice + 1e-9);
				flags.Add(new Flag
				{
					Price	= price,
					Text	= o.Name == "BreakEven"		// v1.4.0: EvansCopyTrader's breakeven exit (rule 14)
								? "Breakeven exit " + Math.Max(0, o.Quantity - o.Filled) + " " + micro
								: stopAtBe ? "Breakeven stop " + Math.Max(0, o.Quantity - o.Filled) + " " + micro
								: (buy ? "Buy " : "Sell ") + kind + " " + Math.Max(0, o.Quantity - o.Filled) + " " + micro,
					Brush	= brush,
					Order	= o
				});
			}
			return flags;
		}

		private static bool IsProduct(Instrument i, string master)
		{
			return i != null && i.MasterInstrument != null && string.Equals(i.MasterInstrument.Name, master, StringComparison.OrdinalIgnoreCase);
		}

		private static bool IsLive(Order o)
		{
			return o != null && o.OrderState != OrderState.Filled && o.OrderState != OrderState.Cancelled && o.OrderState != OrderState.Rejected
				&& o.OrderState != OrderState.Unknown && o.OrderState != OrderState.Initialized;
		}

		private static bool SameOrder(Order a, Order b)
		{
			if (ReferenceEquals(a, b))
				return true;
			return a != null && b != null && !string.IsNullOrEmpty(a.OrderId) && a.OrderId == b.OrderId;
		}

		// The micro's own last price when NinjaTrader has one; else this chart's last close (ES and MES trade within a tick or two).
		private double LastPrice(Instrument i)
		{
			try
			{
				NinjaTrader.Data.MarketData md = i != null ? i.MarketData : null;
				if (md != null && md.Last != null && md.Last.Price > 0)
					return md.Last.Price;
			}
			catch { }
			if (BarsArray != null && BarsArray.Length > 0 && BarsArray[0] != null && BarsArray[0].Count > 0)
				return BarsArray[0].GetClose(BarsArray[0].Count - 1);
			return double.NaN;
		}

		#endregion

		#region Rendering

		protected override void OnRender(ChartControl chartControl, ChartScale chartScale)
		{
			if (dead || Instrument == null || ChartPanel == null || RenderTarget == null)
				return;

			PresentationSource source = PresentationSource.FromVisual(chartControl);
			dpiScale = source != null && source.CompositionTarget != null ? (float)source.CompositionTarget.TransformToDevice.M22 : 1f;
			lastScale = chartScale;
			EnsureDx();
			UpdateActiveAccount(false);
			HookChartTrader();
			placed.Clear();
			hits.Clear();

			Account acct = activeAccount;
			if (acct == null)
				return;
			string chartProduct = Instrument.MasterInstrument.Name;
			string micro;
			bool fullSize = MicroFor.TryGetValue(chartProduct, out micro);

			SharpDX.Direct2D1.AntialiasMode oldMode = RenderTarget.AntialiasMode;
			RenderTarget.AntialiasMode = SharpDX.Direct2D1.AntialiasMode.PerPrimitive;
			try
			{
				if (ShowBanner)
					DrawBanner(acct.Name, fullSize ? chartProduct : null, micro);
				if (ShowCoolDown)
					DrawCoolDown();		// v1.4.0
				// the position first, so it gets the spot nearest the price scale
				if (fullSize)
					foreach (Flag f in Collect(acct, micro).OrderBy(x => x.IsPosition ? 0 : 1))
						DrawFlag(chartScale, f);
				// v1.4.0: the next add level, on the micro's own chart and on its full-size chart
				string product = fullSize ? micro : (MicroFor.ContainsValue(chartProduct) ? chartProduct : null);
				if (ShowNextAdd && product != null)
					DrawNextAdd(chartScale, acct.Name, product);
			}
			finally
			{
				RenderTarget.AntialiasMode = oldMode;
			}
		}

		private void DrawFlag(ChartScale chartScale, Flag f)
		{
			bool dragged = f.Order != null && dragOrder != null && SameOrder(f.Order, dragOrder) && !double.IsNaN(dragPrice);
			double price = dragged ? dragPrice : f.Price;
			float top = ChartPanel.Y, bottom = ChartPanel.Y + ChartPanel.H;
			float y = chartScale.GetYByValue(price);
			float edge = 8f * dpiScale;
			bool above = y < top + edge, below = y > bottom - edge;
			bool interactive = InteractiveFlags && f.Order != null && !above && !below;
			string prefix = interactive ? "✕  " : string.Empty;
			string text = (above ? "↑ " : below ? "↓ " : string.Empty) + prefix + f.Text + (dragged ? "  @ " + price.ToString(CultureInfo.InvariantCulture) : string.Empty);

			using (var layout = new SharpDX.DirectWrite.TextLayout(NinjaTrader.Core.Globals.DirectWriteFactory, text, textFormat, 1000f, 200f))
			{
				float pad = 4f * dpiScale;
				float w = layout.Metrics.Width + 2f * pad, h = layout.Metrics.Height + pad;
				float cy = Math.Max(top + h / 2f + 1f, Math.Min(bottom - h / 2f - 1f, y));
				float right = ChartPanel.X + ChartPanel.W - 4f * dpiScale;
				// v1.2.0: the position flag in the middle of the chart; order flags at the right edge
				bool centered = f.IsPosition && PositionFlagCentered;
				var rect = centered
					? new SharpDX.RectangleF(ChartPanel.X + (ChartPanel.W - w) / 2f, cy - h / 2f, w, h)
					: new SharpDX.RectangleF(right - w, cy - h / 2f, w, h);
				// step left past any flag already drawn at this height
				for (int tries = 0; tries < 8 && Overlaps(rect); tries++)
					rect = new SharpDX.RectangleF(rect.Left - w - 4f * dpiScale, rect.Top, w, h);
				placed.Add(rect);
				if (interactive)
				{
					float xw;
					using (var xl = new SharpDX.DirectWrite.TextLayout(NinjaTrader.Core.Globals.DirectWriteFactory, prefix, textFormat, 200f, 200f))
						xw = xl.Metrics.Width;
					hits.Add(new Hit { Rect = rect, Cancel = new SharpDX.RectangleF(rect.Left, rect.Top, pad + xw, h), Order = f.Order });
				}

				SharpDX.Direct2D1.Brush fill = f.Brush.ToDxBrush(RenderTarget);
				SharpDX.Direct2D1.Brush ink = (IsLight(f.Brush) ? System.Windows.Media.Brushes.Black : System.Windows.Media.Brushes.White).ToDxBrush(RenderTarget);
				try
				{
					if (ShowLines && !above && !below && rect.Left > ChartPanel.X)
					{
						fill.Opacity = f.IsPosition ? 0.85f : dragged ? 0.95f : 0.6f;
						RenderTarget.DrawLine(new SharpDX.Vector2(ChartPanel.X, y), new SharpDX.Vector2(rect.Left, y), fill,
							(f.IsPosition || dragged ? 1.5f : 1f) * dpiScale, f.IsPosition ? dashStyle : dotStyle);
						// a centered flag: the line goes on to the right edge too
						if (centered && rect.Right < ChartPanel.X + ChartPanel.W)
							RenderTarget.DrawLine(new SharpDX.Vector2(rect.Right, y), new SharpDX.Vector2(ChartPanel.X + ChartPanel.W, y), fill, 1.5f * dpiScale, dashStyle);
					}
					fill.Opacity = dragged ? 0.7f : 0.92f;
					RenderTarget.FillRectangle(rect, fill);
					RenderTarget.DrawTextLayout(new SharpDX.Vector2(rect.Left + pad, rect.Top + pad / 2f), layout, ink);
				}
				finally
				{
					fill.Dispose();
					ink.Dispose();
				}
			}
		}

		private void DrawBanner(string account, string fullSizeProduct, string micro)
		{
			double room;
			if (!CopyEngine.MicroOnlyRoom(account, out room))
				return;
			string text = "MICROS ONLY"
				+ (fullSizeProduct != null ? "  ·  " + fullSizeProduct + " orders on this account trade as " + micro : string.Empty)
				+ (double.IsNaN(room) ? string.Empty : "  ·  room " + room.ToString("N0", CultureInfo.InvariantCulture))
				+ "  ·  full size again at " + CopyEngine.MicroBackRoom.ToString("N0", CultureInfo.InvariantCulture) + " when flat";

			using (var layout = new SharpDX.DirectWrite.TextLayout(NinjaTrader.Core.Globals.DirectWriteFactory, text, bannerFormat, Math.Max(100f, ChartPanel.W - 20f), 200f))
			{
				float pad = 6f * dpiScale;
				float w = layout.Metrics.Width + 2f * pad, h = layout.Metrics.Height + pad;
				var rect = new SharpDX.RectangleF(ChartPanel.X + (ChartPanel.W - w) / 2f, ChartPanel.Y + 6f * dpiScale, w, h);
				placed.Add(rect);
				SharpDX.Direct2D1.Brush fill = BannerBrush.ToDxBrush(RenderTarget);
				SharpDX.Direct2D1.Brush ink = (IsLight(BannerBrush) ? System.Windows.Media.Brushes.Black : System.Windows.Media.Brushes.White).ToDxBrush(RenderTarget);
				try
				{
					fill.Opacity = 0.92f;
					RenderTarget.FillRectangle(rect, fill);
					RenderTarget.DrawTextLayout(new SharpDX.Vector2(rect.Left + pad, rect.Top + pad / 2f), layout, ink);
				}
				finally
				{
					fill.Dispose();
					ink.Dispose();
				}
			}
		}

		// v1.4.0: while EvansCopyTrader's cool-down after a losing trade runs (rule 13): white on black at the top, with the time
		// new trades are allowed again. Below the micros-only banner when both show.
		private void DrawCoolDown()
		{
			DateTime until;
			string why;
			if (!CopyEngine.CoolDownActive(out until, out why))
				return;
			string text = "COOL-DOWN  ·  no new trades until " + until.ToString("HH:mm", CultureInfo.InvariantCulture) + (string.IsNullOrEmpty(why) ? string.Empty : "  ·  " + why);
			using (var layout = new SharpDX.DirectWrite.TextLayout(NinjaTrader.Core.Globals.DirectWriteFactory, text, nextAddFormat, Math.Max(100f, ChartPanel.W - 20f), 200f))
			{
				float pad = 6f * dpiScale;
				float w = layout.Metrics.Width + 2f * pad, h = layout.Metrics.Height + pad;
				var rect = new SharpDX.RectangleF(ChartPanel.X + (ChartPanel.W - w) / 2f, ChartPanel.Y + 6f * dpiScale, w, h);
				for (int tries = 0; tries < 4 && Overlaps(rect); tries++)
					rect = new SharpDX.RectangleF(rect.Left, rect.Bottom + 4f * dpiScale, w, h);
				placed.Add(rect);
				SharpDX.Direct2D1.Brush back = System.Windows.Media.Brushes.Black.ToDxBrush(RenderTarget);
				SharpDX.Direct2D1.Brush ink = System.Windows.Media.Brushes.White.ToDxBrush(RenderTarget);
				try
				{
					RenderTarget.FillRectangle(rect, back);
					RenderTarget.DrawRectangle(rect, ink, 1f * dpiScale);
					RenderTarget.DrawTextLayout(new SharpDX.Vector2(rect.Left + pad, rect.Top + pad / 2f), layout, ink);
				}
				finally
				{
					back.Dispose();
					ink.Dispose();
				}
			}
		}

		// v1.4.0: a thin dotted line and a small white-on-black label at the next allowed add level (EvansCopyTrader rule 11).
		private void DrawNextAdd(ChartScale chartScale, string account, string product)
		{
			double level;
			int dir;
			bool full;
			if (!CopyEngine.NextAddLevel(account, product, out level, out dir, out full) || full || double.IsNaN(level) || level <= 0 || dir == 0)
				return;
			float top = ChartPanel.Y, bottom = ChartPanel.Y + ChartPanel.H;
			float y = chartScale.GetYByValue(level);
			if (y < top || y > bottom)
				return;		// off screen: nothing (kept subtle)
			string text = "next add " + Instrument.MasterInstrument.FormatPrice(level) + (dir > 0 ? " or lower" : " or higher");
			using (var layout = new SharpDX.DirectWrite.TextLayout(NinjaTrader.Core.Globals.DirectWriteFactory, text, nextAddFormat, 1000f, 200f))
			{
				float pad = 4f * dpiScale;
				float w = layout.Metrics.Width + 2f * pad, h = layout.Metrics.Height + pad;
				float cy = Math.Max(top + h / 2f + 1f, Math.Min(bottom - h / 2f - 1f, y));
				// v1.4.1: at the left edge, away from the bars printing now; the line runs from it to the right edge
				float left = ChartPanel.X + 4f * dpiScale;
				var rect = new SharpDX.RectangleF(left, cy - h / 2f, w, h);
				for (int tries = 0; tries < 8 && Overlaps(rect); tries++)
					rect = new SharpDX.RectangleF(rect.Right + 4f * dpiScale, rect.Top, w, h);
				placed.Add(rect);
				SharpDX.Direct2D1.Brush line = NextAddBrush.ToDxBrush(RenderTarget);
				SharpDX.Direct2D1.Brush back = System.Windows.Media.Brushes.Black.ToDxBrush(RenderTarget);
				SharpDX.Direct2D1.Brush ink = System.Windows.Media.Brushes.White.ToDxBrush(RenderTarget);
				try
				{
					line.Opacity = 0.7f;
					float panelRight = ChartPanel.X + ChartPanel.W;
					if (rect.Right < panelRight)
						RenderTarget.DrawLine(new SharpDX.Vector2(rect.Right, y), new SharpDX.Vector2(panelRight, y), line, 1f * dpiScale, dotStyle);
					RenderTarget.FillRectangle(rect, back);
					RenderTarget.DrawRectangle(rect, line, 1f * dpiScale);
					RenderTarget.DrawTextLayout(new SharpDX.Vector2(rect.Left + pad, rect.Top + pad / 2f), layout, ink);
				}
				finally
				{
					line.Dispose();
					back.Dispose();
					ink.Dispose();
				}
			}
		}

		private bool Overlaps(SharpDX.RectangleF r)
		{
			foreach (SharpDX.RectangleF p in placed)
				if (r.Left < p.Right && p.Left < r.Right && r.Top < p.Bottom && p.Top < r.Bottom)
					return true;
			return false;
		}

		private static bool IsLight(System.Windows.Media.Brush b)
		{
			var s = b as System.Windows.Media.SolidColorBrush;
			if (s == null)
				return false;
			return 0.299 * s.Color.R + 0.587 * s.Color.G + 0.114 * s.Color.B > 150;
		}

		private void EnsureDx()
		{
			float size = Math.Max(6, FlagFontSize) * dpiScale;
			if (textFormat == null || bannerFormat == null || textFormatSize != size)
			{
				if (textFormat != null) { textFormat.Dispose(); textFormat = null; }
				if (bannerFormat != null) { bannerFormat.Dispose(); bannerFormat = null; }
				textFormat = new SharpDX.DirectWrite.TextFormat(NinjaTrader.Core.Globals.DirectWriteFactory, "Segoe UI",
					SharpDX.DirectWrite.FontWeight.SemiBold, SharpDX.DirectWrite.FontStyle.Normal, size);
				bannerFormat = new SharpDX.DirectWrite.TextFormat(NinjaTrader.Core.Globals.DirectWriteFactory, "Segoe UI",
					SharpDX.DirectWrite.FontWeight.Bold, SharpDX.DirectWrite.FontStyle.Normal, size + 1f * dpiScale);
				textFormatSize = size;
			}
			float naSize = Math.Max(8, NextAddFontSize) * dpiScale;
			if (nextAddFormat == null || nextAddFormatSize != naSize)
			{
				if (nextAddFormat != null) { nextAddFormat.Dispose(); nextAddFormat = null; }
				nextAddFormat = new SharpDX.DirectWrite.TextFormat(NinjaTrader.Core.Globals.DirectWriteFactory, "Segoe UI",
					SharpDX.DirectWrite.FontWeight.Bold, SharpDX.DirectWrite.FontStyle.Normal, naSize);
				nextAddFormatSize = naSize;
			}
			if (dashStyle == null)
				dashStyle = new SharpDX.Direct2D1.StrokeStyle(NinjaTrader.Core.Globals.D2DFactory,
					new SharpDX.Direct2D1.StrokeStyleProperties { DashStyle = SharpDX.Direct2D1.DashStyle.Dash });
			if (dotStyle == null)
				dotStyle = new SharpDX.Direct2D1.StrokeStyle(NinjaTrader.Core.Globals.D2DFactory,
					new SharpDX.Direct2D1.StrokeStyleProperties { DashStyle = SharpDX.Direct2D1.DashStyle.Dot });
		}

		private void DisposeDx()
		{
			if (textFormat != null) { textFormat.Dispose(); textFormat = null; }
			if (bannerFormat != null) { bannerFormat.Dispose(); bannerFormat = null; }
			if (nextAddFormat != null) { nextAddFormat.Dispose(); nextAddFormat = null; }
			if (dashStyle != null) { dashStyle.Dispose(); dashStyle = null; }
			if (dotStyle != null) { dotStyle.Dispose(); dotStyle = null; }
		}

		#endregion

		#region Properties

		[XmlIgnore]
		[Display(Name = "Long position", Description = "Flag and line color for a long micro position.", Order = 1, GroupName = "Flags")]
		public System.Windows.Media.Brush LongBrush { get; set; }

		[Browsable(false)]
		public string LongBrushSerialize
		{
			get { return Serialize.BrushToString(LongBrush); }
			set { LongBrush = Serialize.StringToBrush(value); }
		}

		[XmlIgnore]
		[Display(Name = "Short position", Description = "Flag and line color for a short micro position.", Order = 2, GroupName = "Flags")]
		public System.Windows.Media.Brush ShortBrush { get; set; }

		[Browsable(false)]
		public string ShortBrushSerialize
		{
			get { return Serialize.BrushToString(ShortBrush); }
			set { ShortBrush = Serialize.StringToBrush(value); }
		}

		[XmlIgnore]
		[Display(Name = "Limit orders", Order = 3, GroupName = "Flags")]
		public System.Windows.Media.Brush LimitBrush { get; set; }

		[Browsable(false)]
		public string LimitBrushSerialize
		{
			get { return Serialize.BrushToString(LimitBrush); }
			set { LimitBrush = Serialize.StringToBrush(value); }
		}

		[XmlIgnore]
		[Display(Name = "Stop orders", Order = 4, GroupName = "Flags")]
		public System.Windows.Media.Brush StopBrush { get; set; }

		[Browsable(false)]
		public string StopBrushSerialize
		{
			get { return Serialize.BrushToString(StopBrush); }
			set { StopBrush = Serialize.StringToBrush(value); }
		}

		[XmlIgnore]
		[Display(Name = "Stop limit / MIT orders", Order = 5, GroupName = "Flags")]
		public System.Windows.Media.Brush OtherOrderBrush { get; set; }

		[Browsable(false)]
		public string OtherOrderBrushSerialize
		{
			get { return Serialize.BrushToString(OtherOrderBrush); }
			set { OtherOrderBrush = Serialize.StringToBrush(value); }
		}

		[XmlIgnore]
		[Display(Name = "Micros-only banner", Description = "Banner color while EvansCopyTrader has the account on micros only.", Order = 6, GroupName = "Flags")]
		public System.Windows.Media.Brush BannerBrush { get; set; }

		[Browsable(false)]
		public string BannerBrushSerialize
		{
			get { return Serialize.BrushToString(BannerBrush); }
			set { BannerBrush = Serialize.StringToBrush(value); }
		}

		[Range(6, 30)]
		[Display(Name = "Font size", Order = 7, GroupName = "Flags")]
		public int FlagFontSize { get; set; }

		[Display(Name = "Show lines", Description = "A dashed line across the chart at the position's price and a dotted one at each order's price.", Order = 8, GroupName = "Flags")]
		public bool ShowLines { get; set; }

		[Display(Name = "Position flag in the middle", Description = "On: the position's flag (\"Long 1 MES  +$12.50\") sits in the middle of the chart with its dashed line on both sides. Off: at the right edge like the order flags.", Order = 11, GroupName = "Flags")]
		public bool PositionFlagCentered { get; set; }

		[Display(Name = "Show micros-only banner", Description = "Banner at the top while EvansCopyTrader has the account on micros only (needs the copy trader running).", Order = 9, GroupName = "Flags")]
		public bool ShowBanner { get; set; }

		[Display(Name = "Drag / cancel flags", Description = "Drag a micro order's flag to move the order; click its x to cancel it, like Chart Trader's own flags.", Order = 10, GroupName = "Flags")]
		public bool InteractiveFlags { get; set; }

		[Display(Name = "Show next add level", Description = "While in a micro (MES) trade: a thin dotted line and a small label at the price where the copy trader's 15-point spacing rule allows the next add against the trade (needs EvansCopyTrader running).", Order = 12, GroupName = "Flags")]
		public bool ShowNextAdd { get; set; }

		[XmlIgnore]
		[Display(Name = "Next add line", Description = "Color of the thin dotted line at the next add level (the label stays white on black).", Order = 13, GroupName = "Flags")]
		public System.Windows.Media.Brush NextAddBrush { get; set; }

		[Browsable(false)]
		public string NextAddBrushSerialize
		{
			get { return Serialize.BrushToString(NextAddBrush); }
			set { NextAddBrush = Serialize.StringToBrush(value); }
		}

		[Range(8, 30)]
		[Display(Name = "Next add text size", Order = 14, GroupName = "Flags")]
		public int NextAddFontSize { get; set; }

		[Display(Name = "Show cool-down", Description = "While the copy trader's cool-down after a losing trade runs: a white-on-black notice at the top with the time new trades are allowed again (needs EvansCopyTrader running). Uses the next add text size.", Order = 15, GroupName = "Flags")]
		public bool ShowCoolDown { get; set; }

		[Display(Name = "Chart Trader to the micro", Description = "While EvansCopyTrader has the account on micros only, Chart Trader's Buy Mkt / Sell Mkt send the micro instead (no full-size order goes out) and Close also closes the micro.", Order = 3, GroupName = "Account")]
		public bool RouteChartTraderToMicro { get; set; }

		[Display(Name = "Follow Chart Trader Account", Description = "Show the micro trade of whichever account Chart Trader has selected on this chart. Uncheck to use Account Name below.", Order = 1, GroupName = "Account")]
		public bool FollowChartTraderAccount { get; set; }

		[Display(Name = "Account Name", Description = "Used only when Follow Chart Trader Account is unchecked.", Order = 2, GroupName = "Account")]
		public string AccountName { get; set; }

		#endregion
	}
}

#region NinjaScript generated code. Neither change nor remove.

namespace NinjaTrader.NinjaScript.Indicators
{
	public partial class Indicator : NinjaTrader.Gui.NinjaScript.IndicatorRenderBase
	{
		private Evan.MicroTradeFlags[] cacheMicroTradeFlags;
		public Evan.MicroTradeFlags MicroTradeFlags()
		{
			return MicroTradeFlags(Input);
		}

		public Evan.MicroTradeFlags MicroTradeFlags(ISeries<double> input)
		{
			if (cacheMicroTradeFlags != null)
				for (int idx = 0; idx < cacheMicroTradeFlags.Length; idx++)
					if (cacheMicroTradeFlags[idx] != null &&  cacheMicroTradeFlags[idx].EqualsInput(input))
						return cacheMicroTradeFlags[idx];
			return CacheIndicator<Evan.MicroTradeFlags>(new Evan.MicroTradeFlags(), input, ref cacheMicroTradeFlags);
		}
	}
}

namespace NinjaTrader.NinjaScript.MarketAnalyzerColumns
{
	public partial class MarketAnalyzerColumn : MarketAnalyzerColumnBase
	{
		public Indicators.Evan.MicroTradeFlags MicroTradeFlags()
		{
			return indicator.MicroTradeFlags(Input);
		}

		public Indicators.Evan.MicroTradeFlags MicroTradeFlags(ISeries<double> input )
		{
			return indicator.MicroTradeFlags(input);
		}
	}
}

namespace NinjaTrader.NinjaScript.Strategies
{
	public partial class Strategy : NinjaTrader.Gui.NinjaScript.StrategyRenderBase
	{
		public Indicators.Evan.MicroTradeFlags MicroTradeFlags()
		{
			return indicator.MicroTradeFlags(Input);
		}

		public Indicators.Evan.MicroTradeFlags MicroTradeFlags(ISeries<double> input )
		{
			return indicator.MicroTradeFlags(input);
		}
	}
}

#endregion
