//FILE:		Main.cs

using System;
using System.Collections;
using System.IO;
using DV.Utils;
using UnityEngine;
using UnityModManagerNet;

namespace Fireworks
{
	// =========================
	// NEW YEAR FIREWORKS
	// =========================
	// Silvesterfeuerwerk über den Bahnhöfen und Orten von Derail Valley – in der echten Silvesternacht.
	// Raketen, Explosionen und Funken sind Partikelsysteme, dazu farbiges Licht und Sounds mit Schallverzögerung.
	//
	// Keine Harmony-Patches: ein einziges Event-Abo (WorldStreamingInit.LoadingFinished) und ein MonoBehaviour in der
	// geladenen Welt (verschwindet automatisch mit ihr).
	public static class Main
	{
		public static UnityModManager.ModEntry Mod = null!;

		/// <summary>Eigene Einstellungen (Settings.xml).</summary>
		public static FireworksSettings LocalSettings = null!;

		/// <summary>Wirksame Einstellungen: Einzelspieler/Host = LocalSettings, MP-Client = Werte des Hosts.</summary>
		public static FireworksSettings Settings = null!;

		public static bool ModEnabled { get; private set; } = true;

		private static bool loadingHooked;
		private static float nextScheduleSync;
		private static bool hostDirty;
		private static float hostDirtySince;

		// =========================
		// LOG (nur Wichtiges; Details nur mit Debug-Log)
		// =========================
		public static bool DebugOn => LocalSettings != null && LocalSettings.debugLog;

		public static void Log(string msg)
		{
			if (DebugOn)
				Write("[Fireworks] " + msg, false);
		}

		public static void Info(string msg) => Write("[Fireworks] " + msg, false);

		public static void Warn(string msg) => Write("[Fireworks] " + msg, true);

		// Option "Eigenständiges Mod-Log" (nur mit Debug-Log): alles in Fireworks.log neben Player.log,
		// das vorige als Fireworks-prev.log
		internal static string LogFilePath => Path.Combine(Application.persistentDataPath, "Fireworks.log");
		private static string PrevLogFilePath => Path.Combine(Application.persistentDataPath, "Fireworks-prev.log");
		private static StreamWriter? logWriter;
		private static bool logFailed;

		private static void Write(string line, bool warning)
		{
			if (LocalSettings != null && LocalSettings.debugLog && LocalSettings.ownLogFile && !logFailed)
			{
				try
				{
					if (logWriter == null)
					{
						if (File.Exists(LogFilePath))
						{
							if (File.Exists(PrevLogFilePath))
								File.Delete(PrevLogFilePath);
							File.Move(LogFilePath, PrevLogFilePath);
						}
						logWriter = new StreamWriter(LogFilePath, false, new System.Text.UTF8Encoding(false)) { AutoFlush = true };
						logWriter.WriteLine($"Fireworks log – started {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
					}
					logWriter.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {(warning ? "WARN " : "")}{line}");
					return;
				}
				catch (Exception e)
				{
					logFailed = true;
					Debug.LogWarning("[Fireworks] Own log file not writable, using Player.log: " + e.Message);
				}
			}
			if (warning) Debug.LogWarning(line);
			else Debug.Log(line);
		}

		// =========================
		// LOAD
		// =========================
		public static bool Load(UnityModManager.ModEntry modEntry)
		{
			Mod = modEntry;
			LocalSettings = UnityModManager.ModSettings.Load<FireworksSettings>(modEntry) ?? new FireworksSettings();
			LocalSettings.Sanitize();
			Settings = LocalSettings;

			Loc.LoadExternal(modEntry.Path);
			Fx.LoadSounds(modEntry.Path);		// klein, gleich beim Start
			LaunchSites.Load(modEntry.Path);

			modEntry.OnGUI = SettingsGui.Draw;
			modEntry.OnSaveGUI = OnSaveGUI;
			modEntry.OnToggle = OnToggle;
			modEntry.OnUpdate = OnUpdate;
			modEntry.OnLateUpdate = InitMultiplayer;		// erst wenn alle Mods geladen sind

			// genau EIN Abo pro Spielsitzung
			if (!loadingHooked)
			{
				loadingHooked = true;
				WorldStreamingInit.LoadingFinished += OnLoadingFinished;
			}

			if (WorldStreamingInit.IsLoaded)
				OnLoadingFinished();

			return true;
		}

		private static bool OnToggle(UnityModManager.ModEntry modEntry, bool value)
		{
			ModEnabled = value;
			if (value)
			{
				if (WorldStreamingInit.IsLoaded)
					OnLoadingFinished();
			}
			else
			{
				FireworksController.DetachAll();
			}
			return true;
		}

		private static void OnSaveGUI(UnityModManager.ModEntry modEntry)
		{
			LocalSettings.Sanitize();
			LocalSettings.Save(modEntry);		// nie Host-Werte in die eigene Datei schreiben
			Mp.BroadcastSettings();
		}

		private static void InitMultiplayer(UnityModManager.ModEntry modEntry, float dt)
		{
			modEntry.OnLateUpdate = null;
			Mp.Initialize(modEntry);
		}

		// Host: geänderte Einstellungen gesammelt (höchstens alle 0,5 s), alle 5 s den Zeitplan
		private static void OnUpdate(UnityModManager.ModEntry modEntry, float dt)
		{
			if (!Mp.Available || !Mp.IsHost)
				return;

			if (hostDirty && Time.unscaledTime - hostDirtySince >= 0.5f)
			{
				hostDirty = false;
				Mp.BroadcastSettings();
			}

			if (Time.unscaledTime >= nextScheduleSync)
			{
				nextScheduleSync = Time.unscaledTime + 5f;
				Mp.BroadcastSchedule();
			}
		}

		/// <summary>Aus der Settings-GUI: Werte geändert → sofort anwenden, Host verteilt sie kurz danach.</summary>
		internal static void SettingsChanged()
		{
			LocalSettings.Sanitize();
			if (Mp.IsHost && !hostDirty)
			{
				hostDirty = true;
				hostDirtySince = Time.unscaledTime;
			}
		}

		/// <summary>Zustand (nächste Feuerwerksnacht) in die eigene Datei schreiben.</summary>
		internal static void SaveLocal()
		{
			try { LocalSettings.Save(Mod); }
			catch (Exception e) { Log("Save failed: " + e.Message); }
		}

		/// <summary>Test gestartet/gestoppt → Host schickt den Zeitplan sofort.</summary>
		internal static void ScheduleChanged()
		{
			nextScheduleSync = 0f;
		}

		// =========================
		// WELT GELADEN
		// =========================
		private static void OnLoadingFinished()
		{
			if (!ModEnabled)
				return;

			var cm = SingletonBehaviour<CoroutineManager>.Instance;
			if (cm != null)
				cm.Run(AttachDelayed());
			else
				FireworksController.TryAttach();
		}

		private static IEnumerator AttachDelayed()
		{
			for (int i = 0; i < 10; i++)
				yield return null;
			if (ModEnabled)
				FireworksController.TryAttach();
		}

		// =========================
		// MULTIPLAYER
		// =========================
		/// <summary>MP-Client: Werte vom Host übernehmen (Lautstärke und Logs bleiben die eigenen).</summary>
		internal static void ApplyHostSettings(BinaryReader r)
		{
			var s = LocalSettings.Clone();
			s.ReadSync(r);
			s.Sanitize();
			Settings = s;
		}

		/// <summary>Verbindung getrennt: wieder die eigenen Einstellungen und der eigene Zeitplan.</summary>
		internal static void RestoreLocalSettings()
		{
			Schedule.ResetHostState();
			LaunchSites.ResetHost();
			Settings = LocalSettings;
		}
	}
}
