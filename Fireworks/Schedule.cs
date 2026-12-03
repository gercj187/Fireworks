//FILE:		Schedule.cs

using System;
using UnityEngine;

namespace Fireworks
{
	// =========================
	// ZEITPLAN
	// =========================
	// Eine Feuerwerksnacht läuft immer gleich ab (m = Minuten relativ zu Mitternacht, B = "Beginn vor Mitternacht",
	// A = "Ende nach Mitternacht"):
	//   −B … 0      vereinzelte Raketen: jeder Abschussort startet mit 20 % Chance 1–5 einzelne Raketen mit Abstand
	//   0 … A       Hauptspektakel (volle Stärke), Hintergrund-Sound an
	//   A … 3 Uhr   kontinuierlich weniger, um 3 Uhr ist Schluss; Hintergrund wird leiser und ist bei 1,5 × A weg
	//   Nebel       ab 0 Uhr steigend, bei A am dichtesten, dann mit dem Hintergrund-Sound zurück (bis 1,5 × A);
	//               nur in den Städten mit Feuerwerk (≈ 1 km um den Bahnhof) – vom Berg aus bleibt die Sicht klar
	//
	// Wann ist eine Feuerwerksnacht?
	//   • Test (Debug): die ganze Nacht im Zeitraffer in 4 Minuten
	//   • echtes Silvester nach der Uhr des Rechners (MP: die Mitternacht des HOSTS als UTC-Zeitpunkt)
	//   • Feuerwerksnächte nach SPIELZEIT: alle daysMin…daysMax Spieltage (zufällig, Host würfelt), gleiche Uhrzeiten
	//
	// Welche Rakete wann fliegt, entscheidet ein Hash: im Hauptteil aus der echten UTC-Zeit (Sekunden seit 1970), im
	// Vorlauf aus Abschussort und Nacht – bei allen Spielern gleich, übertragen werden nur Mitternacht/Test/Spieltag.
	internal static class Schedule
	{
		public const double TestLength = 240.0;				// Sekunden
		public const double EndMinute = 180.0;				// 3 Uhr
		private const float MainStrength = 2.2f;			// Stärke des Hauptspektakels

		private static long hostMidnightUtc = -1;		// vom Host (Ticks UTC), 0 = keine Silvesternacht beim Host
		private static long hostTestStartUtc;			// vom Host: Test läuft seit (Ticks UTC), 0 = kein Test
		private static long localTestStartUtc;
		private static int hostNextGameDay = -1;
		private static readonly System.Random rng = new System.Random();
		private static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

		/// <summary>Mitternacht der eigenen Silvesternacht als UTC-Ticks, 0 wenn nicht 31.12./1.1.</summary>
		public static long LocalMidnightUtc()
		{
			DateTime now = DateTime.Now;
			DateTime midnight;
			if (now.Month == 12 && now.Day == 31)
				midnight = now.Date.AddDays(1);
			else if (now.Month == 1 && now.Day == 1)
				midnight = now.Date;
			else
				return 0;
			return midnight.ToUniversalTime().Ticks;
		}

		/// <summary>Nächste Silvester-Mitternacht (lokale Zeit) – für den Tooltip.</summary>
		public static DateTime NextMidnightLocal()
		{
			DateTime now = DateTime.Now;
			if (now.Month == 1 && now.Day == 1)
				return now.Date;
			return new DateTime(now.Year + 1, 1, 1);
		}

		// --- was gerade gilt ---
		private static long MidnightUtc => Mp.IsClient && hostMidnightUtc >= 0 ? hostMidnightUtc : LocalMidnightUtc();
		private static long TestStartUtc => Mp.IsClient ? hostTestStartUtc : localTestStartUtc;
		private static int NextGameDay => Mp.IsClient ? hostNextGameDay : Main.LocalSettings.nextGameDay;

		/// <summary>Werte für den Host-Broadcast.</summary>
		public static void GetState(out long midnightUtc, out long testStartUtc, out int nextGameDay)
		{
			midnightUtc = LocalMidnightUtc();
			testStartUtc = localTestStartUtc;
			nextGameDay = Main.LocalSettings.nextGameDay;
		}

		public static void ApplyHostState(long midnightUtc, long testStartUtc, int nextGameDay)
		{
			hostMidnightUtc = midnightUtc;
			hostTestStartUtc = testStartUtc;
			hostNextGameDay = nextGameDay;
		}

		public static void ResetHostState()
		{
			hostMidnightUtc = -1;
			hostTestStartUtc = 0;
			hostNextGameDay = -1;
		}

		public static void StartTest() => localTestStartUtc = DateTime.UtcNow.Ticks;

		public static void StopTest() => localTestStartUtc = 0;

		public static bool TestRunning => TestStartUtc != 0 && (DateTime.UtcNow.Ticks - TestStartUtc) / (double)TimeSpan.TicksPerSecond < TestLength;

		// =========================
		// NACHT ERKENNEN
		// =========================
		/// <summary>
		/// Ist gerade eine Feuerwerksnacht (von −B bis 3 Uhr)? m = Minuten relativ zu Mitternacht, t = echte Sekunden für
		/// die Raketen-Planung, key = Kennung der Nacht (für den Vorlauf-Hash), test = Zeitraffer-Test.
		/// </summary>
		public static bool Night(FireworksSettings s, out double m, out double t, out int key, out bool test)
		{
			long nowUtc = DateTime.UtcNow.Ticks;
			t = (DateTime.UtcNow - Epoch).TotalSeconds;
			double before = s.minutesBefore;

			// Test: ganze Nacht im Zeitraffer
			long testStart = TestStartUtc;
			if (testStart != 0)
			{
				double e = (nowUtc - testStart) / (double)TimeSpan.TicksPerSecond;
				if (e >= 0 && e < TestLength)
				{
					m = -before + e / TestLength * (EndMinute + before);
					key = unchecked((int)(testStart ^ (testStart >> 32)));
					test = true;
					return true;
				}
			}
			test = false;

			// echtes Silvester
			long midnight = MidnightUtc;
			if (midnight != 0)
			{
				m = (nowUtc - midnight) / (double)TimeSpan.TicksPerMinute;
				if (m >= -before && m < EndMinute)
				{
					key = new DateTime(midnight, DateTimeKind.Utc).Year;
					return true;
				}
			}

			// Feuerwerksnacht nach Spielzeit
			if (GameNight(s, out m, out int day))
			{
				key = day * 7919 + 1;
				return true;
			}

			m = 0;
			key = 0;
			return false;
		}

		// =========================
		// KURVEN
		// =========================
		/// <summary>Stärke des Hauptfeuerwerks (vor Mitternacht 0 – dort nur der Vorlauf).</summary>
		public static float Strength(double m, FireworksSettings s)
		{
			double a = s.minutesAfter;
			if (m < 0 || m >= EndMinute)
				return 0f;
			if (m < a)
				return MainStrength;
			return MainStrength * (1f - Smooth((m - a) / (EndMinute - a)));
		}

		/// <summary>Hintergrund-Sound 0…1: ab Mitternacht, ab A leiser, bei 1,5 × A weg.</summary>
		public static float Ambient(double m, FireworksSettings s)
		{
			double a = s.minutesAfter;
			if (m < 0 || m >= a * 1.5)
				return 0f;
			if (m < a)
				return 1f;
			return 1f - Smooth((m - a) / (a * 0.5));
		}

		/// <summary>
		/// Nebel 0…1 (Anteil am eingestellten Wert): ab Mitternacht steigend, am Ende des Hauptteils (A) maximal, danach
		/// zusammen mit dem Hintergrund-Sound wieder weg (A … 1,5 × A). Wo: siehe FireworksController.FogProximity.
		/// </summary>
		public static float SmokeLevel(FireworksSettings s)
		{
			if (!Night(s, out double m, out _, out _, out _))
				return 0f;
			double a = s.minutesAfter;
			if (m < 0 || m >= a * 1.5)
				return 0f;
			if (m < a)
				return Smooth(m / a);
			return 1f - Smooth((m - a) / (a * 0.5));
		}

		private static float Smooth(double x) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((float)x));

		/// <summary>Vorlauf: Zeitpunkte (Minuten, −B…0) der einzelnen Raketen eines Abschussorts; leer bei 80 % der Orte.</summary>
		public static int PreLaunches(uint siteId, int key, double before, double[] buffer)
		{
			if (before <= 0.01)
				return 0;
			uint h = Shell.Hash32(siteId, unchecked((uint)key) ^ 0xA5A5F00Du);
			if (Shell.Rnd(h, 1) >= 0.2f)
				return 0;
			int n = 1 + Mathf.Min(4, (int)(Shell.Rnd(h, 2) * 5f));
			n = Math.Min(n, buffer.Length);
			// gleichmäßig über den Vorlauf verteilt, je Rakete etwas Zufall → mit Abstand
			for (int i = 0; i < n; i++)
				buffer[i] = -before + before * (i + 0.15 + Shell.Rnd(h, 10u + (uint)i) * 0.7) / n;
			return n;
		}

		// =========================
		// FEUERWERKSNACHT NACH SPIELZEIT
		// =========================
		private static float nextRollCheck;

		// Harte Schalter: AN um (24:00 − B), AUS um 03:00. Dazwischen läuft das Event, außerhalb nie.
		// Einmal an, zählt nur noch die Uhrzeit (kein Datumsvergleich mehr) – bis die Uhr außerhalb AN↔AUS steht.
		private static bool gameOn;
		private static int gameOnDay = -1;

		private static bool InWindow(double minute, double before) => minute >= 1440.0 - before || minute < EndMinute;

		/// <summary>Ist gerade eine Spielzeit-Feuerwerksnacht? m = Spielminuten relativ zu Mitternacht.</summary>
		private static bool GameNight(FireworksSettings s, out double m, out int nightDay)
		{
			m = 0;
			nightDay = -1;
			if (!GameClock.TryGet(out DateTime now))
				return false;
			int day = GameClock.DayNumber(now);
			double minute = now.TimeOfDay.TotalMinutes;
			double before = s.minutesBefore;
			bool inWindow = InWindow(minute, before);
			int d = NextGameDay;

			if (gameOn)
			{
				if (!inWindow)
				{
					// AUS: Uhr steht außerhalb AN↔AUS → Event vorbei, nächste Nacht würfeln
					gameOn = false;
					Main.Log($"Game night off at {now:HH:mm} (day {day})");
					if (!Mp.IsClient)
						RollAfterNight(s, day, gameOnDay);
				}
			}
			else if (inWindow && d >= 0 && ((day == d && minute >= 1440.0 - before) || (day == d + 1 && minute < EndMinute)))
			{
				// AN: Uhr im Fenster am Feuerwerkstag (abends) bzw. am Morgen danach
				gameOn = true;
				gameOnDay = d;
				Main.Log($"Game night on at {now:HH:mm} (day {day}, night of day {d})");
			}

			if (!Mp.IsClient && !gameOn && Time.unscaledTime >= nextRollCheck)
			{
				nextRollCheck = Time.unscaledTime + 1f;
				CheckNextDay(s, day, minute);
			}

			if (!gameOn)
				return false;
			nightDay = gameOnDay;
			m = minute >= 720.0 ? minute - 1440.0 : minute;
			return true;
		}

		// Host/Einzelspieler: noch kein Feuerwerkstag, Tag verpasst oder Spieldatum zurückgesprungen → neu festlegen
		private static void CheckNextDay(FireworksSettings s, int day, double minute)
		{
			int d = Main.LocalSettings.nextGameDay;
			if (d < 0 || d - day > s.daysMax)
				SetNextDay(day + Roll(s), day);					// erstes Mal / anderer Spielstand
			else if (day > d + 1 || (day == d + 1 && minute >= EndMinute && minute < 1440.0 - s.minutesBefore))
				SetNextDay(day + Roll(s), day);					// Nacht verpasst (Zeit übersprungen)
		}

		// nach einer Feuerwerksnacht: ab dieser Nacht weiterzählen
		private static void RollAfterNight(FireworksSettings s, int day, int nightOf)
		{
			int next = Math.Max(day, (nightOf >= 0 ? nightOf : day) + Roll(s));
			if (next <= nightOf)
				next = nightOf + 1;
			SetNextDay(next, day);
		}

		private static void SetNextDay(int next, int day)
		{
			var local = Main.LocalSettings;
			if (local.nextGameDay == next)
				return;
			local.nextGameDay = next;
			Main.SaveLocal();
			Main.ScheduleChanged();
			Main.Info($"Next fireworks night: game day {next} (today {day}, in {next - day} days)");
		}

		private static int Roll(FireworksSettings s) => rng.Next(s.daysMin, s.daysMax + 1);

		/// <summary>Fürs Log: Spieluhr, nächster Feuerwerkstag, Test.</summary>
		public static string Describe(FireworksSettings s)
		{
			string clock = GameClock.TryGet(out DateTime now) ? $"game {now:yyyy-MM-dd HH:mm} (day {GameClock.DayNumber(now)})" : "game clock n/a";
			return $"{clock}, next night day {NextGameDay}, B {s.minutesBefore}, A {s.minutesAfter}{(TestRunning ? ", test" : "")}";
		}

		/// <summary>Für den Tooltip: in wie vielen Spieltagen ist die nächste Feuerwerksnacht? −1 = unbekannt, 0 = heute Nacht.</summary>
		public static int DaysUntilGameNight()
		{
			if (!GameClock.TryGet(out DateTime now))
				return -1;
			int d = NextGameDay;
			if (d < 0)
				return -1;
			int day = GameClock.DayNumber(now);
			return Math.Max(0, d - day);
		}
	}
}
