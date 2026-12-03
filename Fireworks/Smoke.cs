//FILE:		Smoke.cs

using UnityEngine;

namespace Fireworks
{
	// =========================
	// RAUCHSCHWADEN NACH MITTERNACHT (Nebel)
	// =========================
	// Ab dem Höhepunkt um 0 Uhr wird der Nebel des Spiels kontinuierlich dichter (bis "Rauch nach Mitternacht",
	// Standard 75 %), ab ca. 2 Uhr normalisiert er sich langsam (Kurve: Schedule.SmokeLevel).
	//
	// Umsetzung über Unitys Nebel (RenderSettings), jeden Frame in LateUpdate: Ausgangswert ist immer der Nebel, den
	// das Spiel (oder eine Wetter-Mod) gerade selbst eingestellt hat – ändert das Spiel ihn, wird das übernommen.
	// 100 % = dichter Rauch (Sichtweite ca. 250 m); zurückgeschrieben wird, sobald der Rauch weg ist.
	// Im Multiplayer bei allen gleich (hängt nur am synchronisierten Zeitplan und am Host-Wert).
	internal static class Smoke
	{
		private const float FullDensity = 0.012f;		// exponentieller Nebel bei 100 % (Sicht ≈ 3 / 0,012 = 250 m)
		private const float FullEnd = 300f;				// linearer Nebel bei 100 %: Ende der Sicht in m

		private static bool active;
		private static bool baseFogOn;
		private static float baseDensity, baseEnd;
		private static float lastDensity = -1f, lastEnd = -1f;
		private static float level;						// geglättet 0…1

		public static float Level => level;

		/// <summary>Jeden Frame (LateUpdate) mit dem Zielwert 0…1 aufrufen.</summary>
		public static void Tick(float target)
		{
			// sanft nachführen (max. 3 % pro Sekunde) → kein Sprung beim Laden, Umschalten oder Testen
			level = Mathf.MoveTowards(level, Mathf.Clamp01(target), Time.unscaledDeltaTime * 0.03f);

			if (level <= 0.001f)
			{
				if (active)
					Restore();
				return;
			}

			if (!active)
			{
				active = true;
				baseFogOn = RenderSettings.fog;
				baseDensity = RenderSettings.fogDensity;
				baseEnd = RenderSettings.fogEndDistance;
				Main.Log($"Smoke: start (fog {(baseFogOn ? "on" : "off")}, mode {RenderSettings.fogMode}, density {baseDensity:F5}, end {baseEnd:F0})");
			}
			else
			{
				// hat das Spiel seit unserem letzten Schreiben selbst etwas geändert? → neuer Ausgangswert
				if (Mathf.Abs(RenderSettings.fogDensity - lastDensity) > 1e-7f)
					baseDensity = RenderSettings.fogDensity;
				if (Mathf.Abs(RenderSettings.fogEndDistance - lastEnd) > 0.01f)
					baseEnd = RenderSettings.fogEndDistance;
			}

			float d = Mathf.Lerp(baseDensity, Mathf.Max(baseDensity, FullDensity), level);
			float e = Mathf.Lerp(baseEnd, Mathf.Min(baseEnd, FullEnd), level);
			RenderSettings.fog = true;
			RenderSettings.fogDensity = d;
			RenderSettings.fogEndDistance = e;
			lastDensity = d;
			lastEnd = e;
		}

		/// <summary>Nebel des Spiels wiederherstellen.</summary>
		public static void Restore()
		{
			if (!active)
				return;
			active = false;
			level = 0f;
			// nur zurückschreiben, was wir zuletzt selbst gesetzt haben (hat das Spiel inzwischen geändert, bleibt seins)
			if (Mathf.Abs(RenderSettings.fogDensity - lastDensity) <= 1e-7f)
				RenderSettings.fogDensity = baseDensity;
			if (Mathf.Abs(RenderSettings.fogEndDistance - lastEnd) <= 0.01f)
				RenderSettings.fogEndDistance = baseEnd;
			RenderSettings.fog = baseFogOn;
			Main.Log("Smoke: end, fog restored");
		}
	}
}
