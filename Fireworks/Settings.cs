//FILE:		Settings.cs

using System.IO;
using UnityEngine;
using UnityModManagerNet;

namespace Fireworks
{
	// =========================
	// EINSTELLUNGEN
	// =========================
	// Wirksam ist immer Main.Settings:
	//   Einzelspieler / Host → die eigenen Einstellungen (Settings.xml)
	//   MP-Client            → die Werte des Hosts (eigene Datei bleibt unangetastet)
	// Lautstärke, Debug-Log und eigenes Log sind persönlich und werden nie übertragen.
	public class FireworksSettings : UnityModManager.ModSettings
	{
		// --- vom Host vorgegeben ---
		public int minutesBefore = 15;			// ab so vielen Minuten vor Mitternacht vereinzelte Raketen (0…60)
		public int minutesAfter = 60;			// so lange dauert das Hauptspektakel nach Mitternacht (30…120), danach weniger bis 3 Uhr
		public float radiusKm = 15f;			// Sichtweite: Feuerwerk der Bahnhöfe bis zu dieser Entfernung (5…20 km)
		public int smokeMax = 65;				// Nebel durch das Feuerwerk: so dicht wird es (25…75 %)
		public bool townsOnly = true;			// nur Bahnhöfe mit "City"/"Town"/"Factory" im Namen (keine reinen Industriegebiete)
		public int daysMin = 3;					// Feuerwerkstage: so viele Spieltage vergehen mindestens bis zur nächsten Feuerwerksnacht …
		public int daysMax = 10;				// … und höchstens (zufällig dazwischen), je 1…31

		// --- fest (nicht mehr im Menü, immer an bzw. 1) ---
		public float intensity = 1f;			// Menge der Raketen
		public bool lights = true;				// farbiges Licht der Explosionen
		public bool autoSites = true;			// Bahnhöfe ohne feste Abschussorte (sites.json) bekommen automatische Orte
		public bool gameNights = true;			// Feuerwerksnächte nach Spielzeit

		// --- Zustand (nur Host/Einzelspieler, wird mitgespeichert) ---
		public int nextGameDay = -1;			// Spieltag (Tagesnummer), an dessen Abend das nächste Feuerwerk ist; -1 = noch nicht gewürfelt

		// --- persönlich (nicht synchronisiert) ---
		public float volume = 1f;				// Lautstärke der Feuerwerks-Sounds (0…150 %)
		public bool debugLog = false;
		public bool ownLogFile = false;

		public const int BeforeMin = 0, BeforeMax = 60, AfterMin = 30, AfterMax = 120;
		public const float RadiusMin = 5f, RadiusMax = 20f;
		public const int SmokeMin = 25, SmokeMax = 75;
		public const float VolumeMax = 1.5f;
		public const int DaysMin = 1, DaysMax = 31;

		public override void Save(UnityModManager.ModEntry modEntry)
		{
			Save(this, modEntry);
		}

		public void Sanitize()
		{
			intensity = 1f;		// feste Werte (nicht mehr im Menü)
			lights = true;
			autoSites = true;
			gameNights = true;
			minutesBefore = Mathf.Clamp(minutesBefore, BeforeMin, BeforeMax);
			minutesAfter = Mathf.Clamp(minutesAfter, AfterMin, AfterMax);
			radiusKm = Mathf.Clamp(radiusKm, RadiusMin, RadiusMax);
			volume = Mathf.Clamp(volume, 0f, VolumeMax);
			smokeMax = Mathf.Clamp(smokeMax, SmokeMin, SmokeMax);
			daysMin = Mathf.Clamp(daysMin, DaysMin, DaysMax);
			daysMax = Mathf.Clamp(daysMax, DaysMin, DaysMax);
			if (daysMax < daysMin)
				daysMax = daysMin;
		}

		public FireworksSettings Clone() => (FireworksSettings)MemberwiseClone();

		// =========================
		// MULTIPLAYER (Host → Clients)
		// =========================
		public void WriteSync(BinaryWriter w)
		{
			w.Write(intensity);
			w.Write(minutesBefore);
			w.Write(minutesAfter);
			w.Write(radiusKm);
			w.Write(lights);
			w.Write(autoSites);
			w.Write(townsOnly);
			w.Write(smokeMax);
			w.Write(gameNights);
			w.Write(daysMin);
			w.Write(daysMax);
		}

		/// <summary>Liest die Host-Werte; persönliche Werte (Lautstärke, Logs) bleiben die eigenen.</summary>
		public void ReadSync(BinaryReader r)
		{
			intensity = r.ReadSingle();
			minutesBefore = r.ReadInt32();
			minutesAfter = r.ReadInt32();
			radiusKm = r.ReadSingle();
			lights = r.ReadBoolean();
			autoSites = r.ReadBoolean();
			townsOnly = r.ReadBoolean();
			smokeMax = r.ReadInt32();
			gameNights = r.ReadBoolean();
			daysMin = r.ReadInt32();
			daysMax = r.ReadInt32();
		}
	}
}
