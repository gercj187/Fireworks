//FILE:		SettingsGui.cs

using System;
using System.Globalization;
using UnityEngine;
using UnityModManagerNet;

namespace Fireworks
{
	// =========================
	// EINSTELLUNGEN (UMM)
	// =========================
	// Tooltips wie in LongerLoadingDelay/CareerRework: gelbes "?" direkt hinter der Bezeichnung, keine dauerhaften
	// Hinweistexte, Tooltip als eigenes Fenster über dem Mod Manager (TooltipOverlay).
	// MP-Client: nur Hinweis, alle Werte kommen vom Host.
	internal static class SettingsGui
	{
		/// <summary>Editor ohne GUI (Strg+Umschalt+M): feste Abschussorte als leuchtende Säulen anzeigen (nur mit Debug-Log).</summary>
		internal static bool ShowSites;

		public static void Draw(UnityModManager.ModEntry modEntry)
		{
			CaptureArea();
			bool changedBefore = GUI.changed;
			GUI.changed = false;
			var local = Main.LocalSettings;

			if (Mp.IsClient)
			{
				GUILayout.BeginVertical("box");
				GUILayout.Label("<b>" + Loc.T("gui.mp.client") + "</b>", Banner);
				GUILayout.Label(Loc.T("gui.mp.client.text"));
				GUILayout.EndVertical();
				GUILayout.Space(6);
				DrawVolume(local);		// Lautstärke ist persönlich
				DrawDebug(false);
				DrawTooltip();
				GUI.changed |= changedBefore;
				return;
			}

			var s = local;

			GUILayout.BeginVertical("box");
			DateTime mid = Schedule.NextMidnightLocal();
			string from = mid.AddMinutes(-s.minutesBefore).ToString("dd.MM.yyyy HH:mm");
			string to = mid.AddMinutes(Schedule.EndMinute).ToString("HH:mm");
			GUILayout.BeginHorizontal();
			GUILayout.Label("<b>" + Loc.T("gui.title") + "</b>", GUILayout.ExpandWidth(false));
			Tip(Loc.T("tip.title", from, to, NextGameNightText(), FireworksController.ActiveShells, Fx.SoundCount));
			GUILayout.FlexibleSpace();
			GUILayout.EndHorizontal();
			GUILayout.Space(4);

			s.minutesBefore = IntSlider(Loc.T("gui.before"), s.minutesBefore, FireworksSettings.BeforeMin, FireworksSettings.BeforeMax, 5,
				s.minutesBefore + " min", Loc.T("tip.before", s.minutesBefore));
			s.minutesAfter = IntSlider(Loc.T("gui.after"), s.minutesAfter, FireworksSettings.AfterMin, FireworksSettings.AfterMax, 5,
				s.minutesAfter + " min", Loc.T("tip.after", s.minutesAfter, Mathf.RoundToInt(s.minutesAfter * 1.5f)));
			s.radiusKm = FloatSlider(Loc.T("gui.radius"), s.radiusKm, FireworksSettings.RadiusMin, FireworksSettings.RadiusMax, 0.5f,
				F1(s.radiusKm) + " km", Loc.T("tip.radius", F1(s.radiusKm)));
			s.smokeMax = IntSlider(Loc.T("gui.smoke"), s.smokeMax, FireworksSettings.SmokeMin, FireworksSettings.SmokeMax, 5, s.smokeMax + " %",
				Loc.T("tip.smoke", s.smokeMax, Mathf.RoundToInt(Smoke.Level * 100f)));
			s.townsOnly = Toggle(s.townsOnly, " " + Loc.T("gui.townsonly"), Loc.T("tip.townsonly", FireworksController.TownList()));
			GUILayout.EndVertical();
			GUILayout.Space(6);

			// Feuerwerkstage (Feuerwerksnächte nach Spielzeit)
			GUILayout.BeginVertical("box");
			string next = NextGameNightText();
			int oldMin = s.daysMin, oldMax = s.daysMax;
			s.daysMin = IntSlider(Loc.T("gui.daysmin"), s.daysMin, FireworksSettings.DaysMin, FireworksSettings.DaysMax, 1,
				s.daysMin.ToString(), Loc.T("tip.daysmin", s.daysMin, s.daysMax, next));
			s.daysMax = IntSlider(Loc.T("gui.daysmax"), s.daysMax, FireworksSettings.DaysMin, FireworksSettings.DaysMax, 1,
				s.daysMax.ToString(), Loc.T("tip.daysmax", s.daysMax, s.daysMin, next));
			if (s.daysMin != oldMin && s.daysMin > s.daysMax) s.daysMax = s.daysMin;		// Minimum schiebt Maximum mit
			if (s.daysMax != oldMax && s.daysMax < s.daysMin) s.daysMin = s.daysMax;		// und umgekehrt
			GUILayout.EndVertical();
			GUILayout.Space(6);

			DrawVolume(local);

			GUILayout.Space(6);
			GUILayout.BeginHorizontal();
			if (GUILayout.Button(Loc.T("gui.reset"), GUILayout.ExpandWidth(false)))
			{
				var d = new FireworksSettings();
				s.minutesBefore = d.minutesBefore;
				s.minutesAfter = d.minutesAfter;
				s.radiusKm = d.radiusKm;
				s.smokeMax = d.smokeMax;
				s.townsOnly = d.townsOnly;
				s.daysMin = d.daysMin;
				s.daysMax = d.daysMax;
				s.volume = d.volume;
				GUI.changed = true;
			}
			Tip(Loc.T("tip.reset"));
			GUILayout.FlexibleSpace();
			GUILayout.EndHorizontal();

			if (GUI.changed)
				Main.SettingsChanged();

			DrawDebug(true);
			DrawTooltip();
			GUI.changed |= changedBefore;
		}

		private static void DrawVolume(FireworksSettings local)
		{
			GUILayout.BeginVertical("box");
			local.volume = FloatSlider(Loc.T("gui.volume"), local.volume, 0f, FireworksSettings.VolumeMax, 0.05f,
				Mathf.RoundToInt(local.volume * 100f) + " %", Loc.T("tip.volume", Mathf.RoundToInt(local.volume * 100f)));
			GUILayout.EndVertical();
		}

		// "heute Nacht" / "in x Spieltagen" / "Spieluhr nicht verfügbar"
		private static string NextGameNightText()
		{
			int d = Schedule.DaysUntilGameNight();
			if (d < 0)
				return Loc.T("tip.gn.unknown");
			if (d == 0)
				return Loc.T("tip.gn.tonight");
			return Loc.T("tip.gn.in", d);
		}

		private static string F1(float v) => v.ToString("0.0", CultureInfo.InvariantCulture);

		private static string F2(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);

		// Unten rechts: Debug-Log; nur wenn es an ist: eigenständiges Log und (Host/Einzelspieler) Test-Feuerwerk
		private static void DrawDebug(bool canTest)
		{
			var l = Main.LocalSettings;
			GUILayout.BeginHorizontal();
			GUILayout.FlexibleSpace();
			l.debugLog = GUILayout.Toggle(l.debugLog, " " + Loc.T("gui.debug"), GUILayout.ExpandWidth(false));
			GUILayout.EndHorizontal();
			if (!l.debugLog)
				return;

			GUILayout.BeginHorizontal();
			GUILayout.FlexibleSpace();
			l.ownLogFile = GUILayout.Toggle(l.ownLogFile, " " + Loc.T("gui.ownlog"), GUILayout.ExpandWidth(false));
			Tip(Loc.T("tip.ownlog", Main.LogFilePath));
			GUILayout.EndHorizontal();

			if (!canTest)
				return;
			GUILayout.BeginHorizontal();
			GUILayout.FlexibleSpace();
			bool running = Schedule.TestRunning;
			if (GUILayout.Button(running ? Loc.T("gui.teststop") : Loc.T("gui.test"), GUILayout.ExpandWidth(false)))
			{
				if (running) Schedule.StopTest();
				else Schedule.StartTest();
				Main.ScheduleChanged();
			}
			Tip(Loc.T("tip.test"));
			GUILayout.EndHorizontal();

		}

		// =========================
		// GUI-HELFER (wie LongerLoadingDelay)
		// =========================
		private static GUIStyle? tipIconStyle, bannerStyle;

		private static GUIStyle Banner => bannerStyle ??= new GUIStyle(GUI.skin.label)
		{
			richText = true,
			wordWrap = true,
			normal = { textColor = new Color(1f, 0.8f, 0.3f) }
		};

		// "?" mit Tooltip
		private static void Tip(string tip)
		{
			if (string.IsNullOrEmpty(tip))
				return;

			tipIconStyle ??= new GUIStyle(GUI.skin.label)
			{
				fontStyle = FontStyle.Bold,
				normal = { textColor = new Color(1f, 0.8f, 0.3f) }
			};

			bool enabledBefore = GUI.enabled;
			GUI.enabled = true;
			GUILayout.Label(new GUIContent(" ?", tip), tipIconStyle, GUILayout.ExpandWidth(false));
			GUI.enabled = enabledBefore;
		}

		private static bool Toggle(bool value, string label, string tip)
		{
			GUILayout.BeginHorizontal();
			value = GUILayout.Toggle(value, label, GUILayout.ExpandWidth(false));
			Tip(tip);
			GUILayout.FlexibleSpace();
			GUILayout.EndHorizontal();
			return value;
		}

		private static int IntSlider(string label, int value, int min, int max, int step, string valueText, string tip = "")
		{
			GUILayout.BeginHorizontal();
			// "?" direkt hinter der Bezeichnung, nicht hinter dem Slider
			GUILayout.BeginHorizontal(GUILayout.Width(380));
			GUILayout.Label(label, GUILayout.ExpandWidth(false));
			Tip(tip);
			GUILayout.FlexibleSpace();
			GUILayout.EndHorizontal();
			float raw = GUILayout.HorizontalSlider(value, min, max, GUILayout.Width(220));
			GUILayout.Label(" " + valueText, GUILayout.ExpandWidth(false));
			GUILayout.FlexibleSpace();
			GUILayout.EndHorizontal();

			int stepped = Mathf.RoundToInt(raw / step) * step;
			return Mathf.Clamp(stepped, min, max);
		}

		private static float FloatSlider(string label, float value, float min, float max, float step, string valueText, string tip = "")
		{
			GUILayout.BeginHorizontal();
			// "?" direkt hinter der Bezeichnung, nicht hinter dem Slider
			GUILayout.BeginHorizontal(GUILayout.Width(380));
			GUILayout.Label(label, GUILayout.ExpandWidth(false));
			Tip(tip);
			GUILayout.FlexibleSpace();
			GUILayout.EndHorizontal();
			float raw = GUILayout.HorizontalSlider(value, min, max, GUILayout.Width(220));
			GUILayout.Label(" " + valueText, GUILayout.ExpandWidth(false));
			GUILayout.FlexibleSpace();
			GUILayout.EndHorizontal();

			if (Mathf.Abs(raw - value) < 0.00001f)
				return value;		// nicht bewegt → keine Rundungsänderung
			float stepped = Mathf.Round(raw / step) * step;
			return Mathf.Clamp(stepped, min, max);
		}

		// =========================
		// TOOLTIP (Regeln siehe TooltipOverlay)
		// =========================
		private static Rect areaScreen;
		private static System.Reflection.FieldInfo? ummWindowRect;
		private static System.Reflection.PropertyInfo? ummInstance;
		private static bool ummWindowRectSearched;

		/// <summary>Erster Aufruf in Draw: Breite/Lage des Settings-Bereichs merken.</summary>
		private static void CaptureArea()
		{
			Rect r = GUILayoutUtility.GetRect(0f, 0f, GUILayout.ExpandWidth(true));
			if (Event.current.type != EventType.Repaint)
				return;
			Vector2 tl = GUIUtility.GUIToScreenPoint(new Vector2(r.x, r.y));
			areaScreen = new Rect(tl.x, tl.y, r.width, 0f);
		}

		/// <summary>Fensterrechteck des Mod Managers (gleicher Koordinatenraum), sonst ganzer Bildschirm.</summary>
		private static Rect UmmWindow()
		{
			try
			{
				// nur einmal suchen (kein AccessTools-Log-Spam)
				if (!ummWindowRectSearched)
				{
					ummWindowRectSearched = true;
					const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
						| System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static;
					var t = typeof(UnityModManager.UI);
					ummWindowRect = t.GetField("mWindowRect", all) ?? t.GetField("windowRect", all);
					ummInstance = t.GetProperty("Instance", all);
				}
				var ui = ummInstance?.GetValue(null, null);
				if (ummWindowRect != null && ui != null && ummWindowRect.GetValue(ui) is Rect w && w.width > 10f && w.height > 10f)
					return w;
			}
			catch { }
			float sy = Mathf.Abs(GUI.matrix.m11) > 0.0001f ? GUI.matrix.m11 : 1f;
			float sx = Mathf.Abs(GUI.matrix.m00) > 0.0001f ? GUI.matrix.m00 : 1f;
			return new Rect(0f, 0f, Screen.width / sx, Screen.height / sy);
		}

		// Letzter Aufruf in Draw: Tooltip ans Overlay geben und leeren (sonst zeigt UMM ihn zusätzlich)
		private static void DrawTooltip()
		{
			string tip = GUI.tooltip;
			if (Event.current.type != EventType.Repaint)
				return;
			GUI.tooltip = string.Empty;
			if (string.IsNullOrEmpty(tip))
				return;

			Vector2 mouse = GUIUtility.GUIToScreenPoint(Event.current.mousePosition);
			Rect win = UmmWindow();
			float xMin = Mathf.Max(areaScreen.xMin, win.xMin), xMax = Mathf.Min(areaScreen.xMax, win.xMax);
			if (areaScreen.width <= 10f || xMax - xMin < 200f) { xMin = win.xMin; xMax = win.xMax; }
			var area = new Rect(xMin, win.yMin, xMax - xMin, win.height);
			TooltipOverlay.Show(tip, mouse, area, GUI.matrix, GUI.skin);
		}
	}
}
