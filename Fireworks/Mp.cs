//FILE:		Mp.cs

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityModManagerNet;

namespace Fireworks
{
	// =========================
	// MULTIPLAYER (optional, wie CareerRework / LongerLoadingDelay)
	// =========================
	// Die Hauptmod referenziert MultiplayerAPI NICHT. Nur wenn die Multiplayer-Mod aktiv ist, wird
	// Fireworks.Multiplayer.dll (liegt im Mod-Ordner) geladen; sie kapselt alles, was die API braucht.
	//
	// Modell: host-autoritativ
	//   Einstellungen → Host schickt seine Werte, Clients übernehmen sie (Settings bei Clients ausgeblendet)
	//   Zeitplan      → Host schickt alle 5 s seine Silvester-Mitternacht (UTC) und ggf. den Start einer Test-Vorführung
	// Welche Rakete wann wo startet, ist deterministisch (Hash aus Ort + Sekunde) → überall dasselbe Feuerwerk.
	public static class Mp
	{
		private const string MultiplayerModId = "Multiplayer";
		private const string ApiAssemblyName = "MultiplayerAPI";
		private const string IntegrationDll = "Fireworks.Multiplayer.dll";
		private const string BootstrapTypeName = "Fireworks.Multiplayer.Bootstrap";

		private const byte StateVersion = 2;		// 2: Feuerwerksnächte nach Spielzeit
		private const byte KindSettings = 1, KindSchedule = 2;

		private static Func<bool>? isClient, isHost;
		private static Action<byte[]>? broadcast;
		private static bool initialized;

		public static bool Available { get; private set; }

		/// <summary>Client hat die Einstellungen des Hosts erhalten.</summary>
		public static bool HasHostState { get; private set; }

		/// <summary>Mit einem fremden Host verbunden.</summary>
		public static bool IsClient
		{
			get
			{
				try { return isClient != null && isClient(); }
				catch { return false; }
			}
		}

		/// <summary>Eigene Multiplayer-Sitzung läuft (Host).</summary>
		public static bool IsHost
		{
			get
			{
				try { return isHost != null && isHost(); }
				catch { return false; }
			}
		}

		// =========================
		// LADEN DER INTEGRATION (genau einmal)
		// =========================
		public static void Initialize(UnityModManager.ModEntry modEntry)
		{
			if (initialized)
				return;
			initialized = true;

			try
			{
				var multiplayer = UnityModManager.FindMod(MultiplayerModId);
				bool apiLoaded = AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == ApiAssemblyName);

				if (multiplayer == null || !multiplayer.Enabled || !apiLoaded)
				{
					Main.Info("Multiplayer available: False");
					return;
				}

				string path = Path.Combine(modEntry.Path, IntegrationDll);
				if (!File.Exists(path))
				{
					Main.Warn(IntegrationDll + " not found – multiplayer sync disabled.");
					return;
				}

				var asm = Assembly.LoadFile(path);
				var bootstrap = asm.GetType(BootstrapTypeName);
				if (bootstrap == null)
				{
					Main.Warn(BootstrapTypeName + " not found – multiplayer sync disabled.");
					return;
				}

				var init = bootstrap.GetMethod("Initialize", BindingFlags.Public | BindingFlags.Static);
				bool ok = init != null && (bool)init.Invoke(null, new object[]
				{
					modEntry.Info.Id,
					(Action<byte[]>)OnStateReceived,
					(Func<byte[]>)BuildState,
					(Action)OnClientStopped,
					(Action<string>)(msg => Main.Log("MP: " + msg))
				});

				if (!ok)
				{
					Main.Info("Multiplayer available: False (API not ready)");
					return;
				}

				isClient = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), bootstrap.GetMethod("IsClient", BindingFlags.Public | BindingFlags.Static)!);
				isHost = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), bootstrap.GetMethod("IsHost", BindingFlags.Public | BindingFlags.Static)!);
				broadcast = (Action<byte[]>)Delegate.CreateDelegate(typeof(Action<byte[]>), bootstrap.GetMethod("Broadcast", BindingFlags.Public | BindingFlags.Static)!);

				Available = true;
				Main.Info("Multiplayer available: True");
			}
			catch (Exception e)
			{
				Main.Warn("Multiplayer integration failed: " + e.Message);
				isClient = isHost = null;
				broadcast = null;
				Available = false;
			}
		}

		// =========================
		// HOST: Einstellungen senden
		// =========================
		public static void BroadcastSettings()
		{
			if (!Available || broadcast == null || !IsHost)
				return;

			try
			{
				broadcast(BuildState());
			}
			catch (Exception e)
			{
				Main.Warn("MP broadcast failed: " + e.Message);
			}
		}

		private static byte[] BuildState()
		{
			using var ms = new MemoryStream();
			using var w = new BinaryWriter(ms);

			w.Write(StateVersion);
			w.Write(KindSettings);
			Main.LocalSettings.WriteSync(w);
			LaunchSites.WriteSync(w);			// feste Abschussorte des Hosts

			w.Flush();
			return ms.ToArray();
		}

		/// <summary>Host: Silvester-Mitternacht (UTC-Ticks, 0 = keine) und Start einer Test-Vorführung an alle Clients.</summary>
		public static void BroadcastSchedule()
		{
			if (!Available || broadcast == null || !IsHost)
				return;

			try
			{
				Schedule.GetState(out long midnight, out long test, out int nextGameDay);
				using var ms = new MemoryStream();
				using var w = new BinaryWriter(ms);
				w.Write(StateVersion);
				w.Write(KindSchedule);
				w.Write(midnight);
				w.Write(test);
				w.Write(nextGameDay);
				w.Flush();
				broadcast(ms.ToArray());
			}
			catch (Exception e)
			{
				Main.Log("MP schedule broadcast failed: " + e.Message);
			}
		}

		// =========================
		// CLIENT: Einstellungen übernehmen
		// =========================
		private static void OnStateReceived(byte[] data)
		{
			if (data == null || data.Length == 0 || !IsClient)
				return;

			try
			{
				using var ms = new MemoryStream(data);
				using var r = new BinaryReader(ms);

				byte version = r.ReadByte();
				if (version != StateVersion)
				{
					Main.Warn($"MP: unknown settings version {version} (expected {StateVersion}) – host uses another mod version");
					return;
				}

				byte kind = r.ReadByte();
				if (kind == KindSchedule)
				{
					Schedule.ApplyHostState(r.ReadInt64(), r.ReadInt64(), r.ReadInt32());
					return;
				}
				if (kind != KindSettings)
					return;

				Main.ApplyHostSettings(r);
				LaunchSites.ReadSync(r);

				if (!HasHostState)
				{
					HasHostState = true;
					Main.Info("MP: settings received from host.");
				}
			}
			catch (Exception e)
			{
				Main.Warn("MP: settings could not be read: " + e.Message);
			}
		}

		private static void OnClientStopped()
		{
			if (!HasHostState)
				return;

			HasHostState = false;
			Main.RestoreLocalSettings();
			Main.Log("MP: disconnected → local settings restored");
		}
	}
}
