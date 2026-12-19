// EvansCopyTraderCards v0.1.2 (2026-11-01)
//
// The chart side of EvansCopyTrader: shows the engine's open cards on the chart (the trader looks
// at the chart, not the monitor window) and plays a sound when a new card appears. It is a thin
// client of the engine in AddOns\EvansCopyTrader\CopyEngine.cs: it computes nothing itself, and it
// starts the engine if the monitor window has not. Acknowledging a card here clears it everywhere.
//
// Cards follow the RedNewsLines look: a flat card with a colored left edge (red critical, amber
// warning, blue info), title, detail, account and time, and an Acknowledge button. Sounds play once
// per card across all charts. Nothing here trades.

#region Using declarations
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml.Serialization;
using NinjaTrader.Cbi;
using NinjaTrader.Gui;
using NinjaTrader.Gui.Chart;
using NinjaTrader.NinjaScript;
using NinjaTrader.NinjaScript.AddOns;
#endregion

namespace NinjaTrader.NinjaScript.Indicators.Evan
{
	public class EvansCopyTraderCards : Indicator
	{
		private const string Version = "0.1.0";
		private static readonly object soundLock = new object();
		private static readonly HashSet<int> soundedCards = new HashSet<int>();	// one sound per card, process-wide

		private Grid host;
		private StackPanel stack;
		private string lastSig = "";
		private bool hooked, dead;

		private static readonly Brush CardBack = Frozen(0xEB, 0x17, 0x19, 0x1D);
		private static readonly Brush CardText = Frozen(0xFF, 0xF2, 0xF3, 0xF5);
		private static readonly Brush CardSub = Frozen(0xFF, 0xB4, 0xB9, 0xC2);
		private static readonly Brush EdgeRed = Frozen(0xFF, 0xE5, 0x48, 0x4D);
		private static readonly Brush EdgeAmber = Frozen(0xFF, 0xE6, 0xA2, 0x3C);
		private static readonly Brush EdgeBlue = Frozen(0xFF, 0x4A, 0x90, 0xE2);

		private static Brush Frozen(byte a, byte r, byte g, byte b)
		{
			var br = new SolidColorBrush(Color.FromArgb(a, r, g, b));
			br.Freeze();
			return br;
		}

		public override string DisplayName => State == State.SetDefaults ? Name : string.Empty;

		protected override void OnStateChange()
		{
			if (State == State.SetDefaults)
			{
				Description = "Shows EvansCopyTrader's cards on the chart and plays a sound when a new one appears.";
				Name = "EvansCopyTraderCards";
				Calculate = Calculate.OnBarClose;
				IsOverlay = true;
				IsChartOnly = true;
				DisplayInDataBox = false;
				PaintPriceMarkers = false;
				IsSuspendedWhileInactive = false;

				Placement = CardPlacement.Center;
				TopOffset = 8;
				MaxCards = 4;
				CardFontSize = 12;
				CardWidth = 320;
				SoundCritical = "Alert1.wav";
				SoundWarning = "Alert2.wav";
				SoundInfo = "";
				ShowInfoCards = false;
			}
			else if (State == State.Historical)
			{
				ChartControl chartControl = ChartControl;
				if (chartControl == null) return;
				chartControl.Dispatcher.InvokeAsync(() =>
				{
					if (State >= State.Terminated || dead) return;
					AddHost();
					if (!hooked)
					{
						CopyEngine.AddRef("cards chart");
						CopyEngine.Updated += OnEngineUpdated;
						CopyEngine.CardRaised += OnCardRaised;
						hooked = true;
					}
					Rebuild();
				});
			}
			else if (State == State.Terminated)
			{
				dead = true;
				if (hooked)
				{
					CopyEngine.Updated -= OnEngineUpdated;
					CopyEngine.CardRaised -= OnCardRaised;
					CopyEngine.Release();
					hooked = false;
				}
				ChartControl chartControl = ChartControl;
				if (chartControl != null)
					chartControl.Dispatcher.InvokeAsync(() => RemoveHost());
			}
		}

		protected override void OnBarUpdate() { }

		// ---------------------------------------------------------------- engine events
		private void OnEngineUpdated()
		{
			if (dead || ChartControl == null) return;
			try { ChartControl.Dispatcher.InvokeAsync(() => { if (!dead) Rebuild(); }); } catch { }
		}

		private void OnCardRaised(Card c)
		{
			if (dead || c == null) return;
			if (c.Severity == CardSeverity.Info && !ShowInfoCards) return;
			lock (soundLock)
			{
				if (soundedCards.Contains(c.Id)) return;
				soundedCards.Add(c.Id);
				while (soundedCards.Count > 500) soundedCards.Remove(soundedCards.First());
			}
			string file = c.Severity == CardSeverity.Critical ? SoundCritical : c.Severity == CardSeverity.Warning ? SoundWarning : SoundInfo;
			string path = ResolveSoundPath(file);
			string message = "[CopyTrader] " + (c.Account.Length > 0 ? c.Account + ": " : "") + c.Title + " - " + c.Detail;
			if (State == State.Realtime)
			{
				try
				{
					Brush back = c.Severity == CardSeverity.Critical ? Brushes.DarkRed : c.Severity == CardSeverity.Warning ? Brushes.DarkOrange : Brushes.DarkSlateBlue;
					TriggerCustomEvent(o => Alert("EvansCopyTrader" + c.Id, Priority.High, message, path, 0, back, Brushes.White), null);
					return;
				}
				catch { }
			}
			PlaySoundFile(path);
		}

		private static void PlaySoundFile(string path)
		{
			try
			{
				if (!string.IsNullOrEmpty(path) && File.Exists(path))
					new System.Media.SoundPlayer(path).Play();
			}
			catch { }
		}

		private static string ResolveSoundPath(string sound)
		{
			if (string.IsNullOrWhiteSpace(sound)) return string.Empty;
			sound = sound.Trim();
			if (Path.IsPathRooted(sound)) return sound;
			return Path.Combine(NinjaTrader.Core.Globals.InstallDir, "sounds", sound);
		}

		// ---------------------------------------------------------------- chart overlay (UI thread)
		private void AddHost()
		{
			if (host != null || ChartControl == null) return;
			stack = new StackPanel { Orientation = Orientation.Vertical };
			bool center = Placement == CardPlacement.Center;
			host = new Grid
			{
				HorizontalAlignment = Placement == CardPlacement.TopLeft ? HorizontalAlignment.Left : Placement == CardPlacement.TopRight ? HorizontalAlignment.Right : HorizontalAlignment.Center,
				VerticalAlignment = center ? VerticalAlignment.Center : VerticalAlignment.Top,
				Margin = new Thickness(Placement == CardPlacement.TopLeft ? 8 : 0, center ? 0 : Math.Max(0, TopOffset), Placement == CardPlacement.TopRight ? 8 : 0, 0)
			};
			host.Children.Add(stack);
			UserControlCollection.Add(host);
		}

		private void RemoveHost()
		{
			if (host == null) return;
			try { UserControlCollection.Remove(host); } catch { }
			host = null;
			stack = null;
		}

		private void Rebuild()
		{
			if (stack == null) return;
			List<Card> cards = CopyEngine.Cards(true).Where(c => ShowInfoCards || c.Severity != CardSeverity.Info).Take(Math.Max(1, MaxCards)).ToList();
			string sig = string.Join("|", cards.Select(c => c.Id + ":" + c.Detail.Length));
			if (sig == lastSig) return;
			lastSig = sig;
			stack.Children.Clear();
			foreach (Card c in cards)
				stack.Children.Add(BuildCard(c));
		}

		private UIElement BuildCard(Card c)
		{
			Brush edge = c.Severity == CardSeverity.Critical ? EdgeRed : c.Severity == CardSeverity.Warning ? EdgeAmber : EdgeBlue;
			var content = new StackPanel();
			content.Children.Add(new TextBlock { Text = c.Title, FontSize = Math.Max(8, CardFontSize), FontWeight = FontWeights.SemiBold, Foreground = CardText, TextWrapping = TextWrapping.Wrap });
			content.Children.Add(new TextBlock { Text = c.Detail, FontSize = Math.Max(8, CardFontSize - 1), Foreground = CardText, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
			content.Children.Add(new TextBlock { Text = c.Time.ToString("h:mm:ss tt", CultureInfo.InvariantCulture) + (c.Account.Length > 0 ? "   " + c.Account : ""), FontSize = Math.Max(8, CardFontSize - 2), Foreground = CardSub, Margin = new Thickness(0, 2, 0, 0) });
			int id = c.Id;
			var buttons = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
			if (c.Actions != null)
				foreach (string action in c.Actions)
				{
					string a = action;
					var b = new Button { Content = a, Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 6, 0), FontSize = Math.Max(8, CardFontSize - 1), FontWeight = FontWeights.SemiBold };
					b.Click += (o, e) => { CopyEngine.CardAction(id, a); Rebuild(); };
					buttons.Children.Add(b);
				}
			var ack = new Button { Content = c.Actions != null ? "Later" : c.Sticky ? "Acknowledge" : "Dismiss", Padding = new Thickness(10, 2, 10, 2), FontSize = Math.Max(8, CardFontSize - 1) };
			ack.Click += (o, e) => { CopyEngine.Acknowledge(id); Rebuild(); };
			buttons.Children.Add(ack);
			content.Children.Add(buttons);
			return new Border
			{
				Background = CardBack,
				BorderBrush = edge,
				BorderThickness = new Thickness(4, 0, 0, 0),
				CornerRadius = new CornerRadius(6),
				Padding = new Thickness(10, 6, 12, 6),
				Margin = new Thickness(0, 0, 0, 6),
				Width = Math.Max(200, CardWidth),
				Child = content
			};
		}

		// ---------------------------------------------------------------- properties
		#region Properties
		// No [NinjaScriptProperty] on the enum input: the generated region cannot see an enum outside its namespace.
		[Display(Name = "Placement", Order = 1, GroupName = "1. Cards")]
		public CardPlacement Placement { get; set; }

		[NinjaScriptProperty]
		[Range(0, 400)]
		[Display(Name = "Top offset (px)", Order = 2, GroupName = "1. Cards")]
		public int TopOffset { get; set; }

		[NinjaScriptProperty]
		[Range(1, 10)]
		[Display(Name = "Max cards shown", Order = 3, GroupName = "1. Cards")]
		public int MaxCards { get; set; }

		[NinjaScriptProperty]
		[Range(8, 24)]
		[Display(Name = "Font size", Order = 4, GroupName = "1. Cards")]
		public int CardFontSize { get; set; }

		[NinjaScriptProperty]
		[Range(200, 800)]
		[Display(Name = "Card width (px)", Order = 5, GroupName = "1. Cards")]
		public int CardWidth { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "Show info cards", Description = "Blue informational cards too, not only warnings and critical ones", Order = 6, GroupName = "1. Cards")]
		public bool ShowInfoCards { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "Critical sound", Description = "File name in NinjaTrader's sounds folder, or a full path. Empty = silent.", Order = 1, GroupName = "2. Sounds")]
		public string SoundCritical { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "Warning sound", Order = 2, GroupName = "2. Sounds")]
		public string SoundWarning { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "Info sound", Order = 3, GroupName = "2. Sounds")]
		public string SoundInfo { get; set; }
		#endregion
	}
}

namespace NinjaTrader.NinjaScript.Indicators
{
	// Enums used by [NinjaScriptProperty] inputs must live in the Indicators namespace (the generated region is there).
	public enum CardPlacement { Center, TopLeft, TopCenter, TopRight }
}

#region NinjaScript generated code. Neither change nor remove.

namespace NinjaTrader.NinjaScript.Indicators
{
	public partial class Indicator : NinjaTrader.Gui.NinjaScript.IndicatorRenderBase
	{
		private Evan.EvansCopyTraderCards[] cacheEvansCopyTraderCards;
		public Evan.EvansCopyTraderCards EvansCopyTraderCards(int topOffset, int maxCards, int cardFontSize, int cardWidth, bool showInfoCards, string soundCritical, string soundWarning, string soundInfo)
		{
			return EvansCopyTraderCards(Input, topOffset, maxCards, cardFontSize, cardWidth, showInfoCards, soundCritical, soundWarning, soundInfo);
		}

		public Evan.EvansCopyTraderCards EvansCopyTraderCards(ISeries<double> input, int topOffset, int maxCards, int cardFontSize, int cardWidth, bool showInfoCards, string soundCritical, string soundWarning, string soundInfo)
		{
			if (cacheEvansCopyTraderCards != null)
				for (int idx = 0; idx < cacheEvansCopyTraderCards.Length; idx++)
					if (cacheEvansCopyTraderCards[idx] != null && cacheEvansCopyTraderCards[idx].TopOffset == topOffset && cacheEvansCopyTraderCards[idx].MaxCards == maxCards && cacheEvansCopyTraderCards[idx].CardFontSize == cardFontSize && cacheEvansCopyTraderCards[idx].CardWidth == cardWidth && cacheEvansCopyTraderCards[idx].ShowInfoCards == showInfoCards && cacheEvansCopyTraderCards[idx].SoundCritical == soundCritical && cacheEvansCopyTraderCards[idx].SoundWarning == soundWarning && cacheEvansCopyTraderCards[idx].SoundInfo == soundInfo && cacheEvansCopyTraderCards[idx].EqualsInput(input))
						return cacheEvansCopyTraderCards[idx];
			return CacheIndicator<Evan.EvansCopyTraderCards>(new Evan.EvansCopyTraderCards(){ TopOffset = topOffset, MaxCards = maxCards, CardFontSize = cardFontSize, CardWidth = cardWidth, ShowInfoCards = showInfoCards, SoundCritical = soundCritical, SoundWarning = soundWarning, SoundInfo = soundInfo }, input, ref cacheEvansCopyTraderCards);
		}
	}
}

namespace NinjaTrader.NinjaScript.MarketAnalyzerColumns
{
	public partial class MarketAnalyzerColumn : MarketAnalyzerColumnBase
	{
		public Indicators.Evan.EvansCopyTraderCards EvansCopyTraderCards(int topOffset, int maxCards, int cardFontSize, int cardWidth, bool showInfoCards, string soundCritical, string soundWarning, string soundInfo)
		{
			return indicator.EvansCopyTraderCards(Input, topOffset, maxCards, cardFontSize, cardWidth, showInfoCards, soundCritical, soundWarning, soundInfo);
		}

		public Indicators.Evan.EvansCopyTraderCards EvansCopyTraderCards(ISeries<double> input , int topOffset, int maxCards, int cardFontSize, int cardWidth, bool showInfoCards, string soundCritical, string soundWarning, string soundInfo)
		{
			return indicator.EvansCopyTraderCards(input, topOffset, maxCards, cardFontSize, cardWidth, showInfoCards, soundCritical, soundWarning, soundInfo);
		}
	}
}

namespace NinjaTrader.NinjaScript.Strategies
{
	public partial class Strategy : NinjaTrader.Gui.NinjaScript.StrategyRenderBase
	{
		public Indicators.Evan.EvansCopyTraderCards EvansCopyTraderCards(int topOffset, int maxCards, int cardFontSize, int cardWidth, bool showInfoCards, string soundCritical, string soundWarning, string soundInfo)
		{
			return indicator.EvansCopyTraderCards(Input, topOffset, maxCards, cardFontSize, cardWidth, showInfoCards, soundCritical, soundWarning, soundInfo);
		}

		public Indicators.Evan.EvansCopyTraderCards EvansCopyTraderCards(ISeries<double> input , int topOffset, int maxCards, int cardFontSize, int cardWidth, bool showInfoCards, string soundCritical, string soundWarning, string soundInfo)
		{
			return indicator.EvansCopyTraderCards(input, topOffset, maxCards, cardFontSize, cardWidth, showInfoCards, soundCritical, soundWarning, soundInfo);
		}
	}
}

#endregion
