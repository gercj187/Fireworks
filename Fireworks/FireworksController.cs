//FILE:		FireworksController.cs

using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Audio;

namespace Fireworks
{
	// =========================
	// FEUERWERK-STEUERUNG
	// =========================
	// Lebt in der geladenen Welt (verschwindet mit ihr). In der Silvesternacht:
	//   • Abschussorte NUR an Bahnhöfen: je Bahnhof ein Hauptort nahe dem Stationsbüro plus 7 weitere Orte im Umkreis
	//     von höchstens 1 km um das Stationsbüro – keine Raketen mitten in der Natur.
	//     Alle Orte hängen am Bahnhof → im Multiplayer bei allen Spielern an derselben Stelle.
	//   • Sichtweite (Einstellung "Reichweite", Standard 15 km): Bahnhöfe bis zu dieser Entfernung schießen.
	//     Liegt eine Explosion hinter der Sichtweite der Kamera (farClipPlane), wird sie maßstäblich verkleinert
	//     näher an die Kamera gesetzt (gleiche Richtung, gleiche scheinbare Größe) → auch 15 km entfernt sichtbar.
	//   • Pro Ort und Sekunde entscheidet ein Hash (Ort, Sekunde), ob und welche Raketen starten – nur aus der Zeit
	//     relativ zur Mitternacht berechnet → alle Spieler sehen dieselben Raketen.
	//   • Raketen kommen aus einem Pool (höchstens MaxShells gleichzeitig), Sounds aus einem Quellen-Pool. Eine Stimme
	//     wird erst belegt, wenn der Schall ankommt (ferne Knalle blockieren keine Stimmen während der Laufzeit).
	//   • Feste Abschussorte aus sites.json (z. B. Wohngegenden) haben Vorrang: ein Bahnhof mit festen Orten nutzt nur
	//     diese. Mit "Abschussorte anzeigen" (Editor) steht über jedem festen Ort eine leuchtende Säule.
	//   • Dazu ein leiser Hintergrund aus der Ferne (ambient_*.wav), dessen Lautstärke dem Feuerwerk ringsum folgt.
	internal sealed class FireworksController : MonoBehaviour
	{
		private const int MaxShells = 240;
		private const int MaxLights = 16;
		private const int AudioVoices = 48;
		private const float SpeedOfSound = 343f;
		private const float BaseRate = 0.55f;		// Raketen pro Sekunde je Gewicht 1 bei Stärke 1
		private const float StationRadius = 1000f;	// Abschussorte höchstens so weit vom Stationsbüro
		private const int SitesPerStation = 7;		// zusätzlich zum Hauptort
		private const float SmallStationRadius = 400f;	// Bahnhöfe ohne Stadt (kein "City"/"Town"/"Factory"): kleinerer Umkreis
		private const float SoundMaxDist = 2000f;	// Explosionen höchstens bis hierhin hörbar (ab 1500 m ausgeblendet)
		private const float NearSoundDist = 500f;	// Einzelsounds (Abschuss, Knall, Knaller, Knistern) nur bis hierhin
		private const float NearFade = 100f;
		private const float AmbientMaxDist = 2000f;	// Hintergrund nur bis so weit vom nächsten Bahnhof mit Feuerwerk (ab 1500 m ausblenden)		// Überblendung Einzelsound ↔ ferner Knall um die 500-m-Grenze

		internal static FireworksController? Current { get; private set; }

		private sealed class Site
		{
			public uint Id;
			public Transform Anchor = null!;
			public Vector3 Offset;			// waagerecht vom Stationsbüro
			public float GroundDy;			// Bodenhöhe relativ zum Stationsbüro
			public float Weight;			// 1 = Hauptort/fester Ort, 0,6 = weiterer automatischer Ort
			public bool Small;				// Bahnhof ohne Stadt (kleinerer Umkreis)
			public bool Fixed;				// aus sites.json (genau dort starten, kaum Streuung)
			public Vector3 Position => Anchor.position + Offset + Vector3.up * GroundDy;
		}

		private struct Pending
		{
			public double T;
			public Site Site;
			public uint Hash;
		}

		private struct PendingSound
		{
			public float At;				// Time.unscaledTime, wann der Schall ankommt
			public AudioClip Clip;
			public Vector3 Pos;
			public float Dist, Volume, MinDist, Pitch;
		}

		private readonly List<Site> sites = new List<Site>();
		private readonly List<Transform> siteStations = new List<Transform>();
		private readonly List<float> siteStationRadius = new List<float>();		// Nebel-Umkreis je Bahnhof	// Stationsbüros mit Abschussorten (für den Hintergrund)
		private readonly List<Pending> pending = new List<Pending>();
		private readonly List<PendingSound> pendingSounds = new List<PendingSound>();
		private readonly List<Shell> pool = new List<Shell>();
		private readonly List<Shell> active = new List<Shell>();
		private readonly List<AudioSource> voices = new List<AudioSource>();
		private AudioSource? ambient;
		private AudioLowPassFilter? ambientLowPass;
		private float ambientActivity;
		private float ambientBase;

		private int siteRevision = -1;
		private long lastSecond = long.MinValue;
		private float nextSiteRefresh;
		private bool wasActive;
		internal static int ActiveShells { get; private set; }
		internal static int SiteCount { get; private set; }

		// =========================
		// LEBENSZYKLUS
		// =========================
		internal static void TryAttach()
		{
			if (Current != null)
				return;
			var go = new GameObject("Fireworks");		// in der Welt-Szene → wird mit ihr entladen
			Current = go.AddComponent<FireworksController>();
		}

		internal static void DetachAll()
		{
			if (Current != null)
				Destroy(Current.gameObject);
			Current = null;
		}

		private void Awake()
		{
			Fx.EnsureMaterial();
			Fx.FindMixerGroup();
		}

		// Rauch nach Mitternacht: nach dem Spiel (das den Nebel evtl. in Update setzt) anwenden
		private void LateUpdate()
		{
			var s = Main.Settings;
			float target = Main.ModEnabled && s.smokeMax > 0 ? Schedule.SmokeLevel(s) * s.smokeMax / 100f * FogProximity() : 0f;
			Smoke.Tick(target);
		}

		// Nebel nur für Spieler im Feuerwerk: bis 1 km vom Stationsbüro eines Bahnhofs mit Feuerwerk (bzw. 400 m von einem
		// Abschussort) voll, bis 1,5 km (700 m) auf 0. Verlässt man den Bereich, baut sich der Nebel gleichmäßig ab (Smoke glättet).
		private float fogProx, nextFogCheck;

		private float FogProximity()
		{
			if (Time.unscaledTime < nextFogCheck)
				return fogProx;
			nextFogCheck = Time.unscaledTime + 0.5f;
			var cam = Camera.main;
			if (cam == null || sites.Count == 0)
				return fogProx = 0f;
			Vector3 p = cam.transform.position;
			float a = 0f, site = float.MaxValue;
			for (int i = 0; i < siteStations.Count; i++)
			{
				var tr = siteStations[i];
				if (tr == null)
					continue;
				float r = siteStationRadius[i];
				float d = new Vector2(tr.position.x - p.x, tr.position.z - p.z).magnitude;
				a = Mathf.Max(a, 1f - Mathf.InverseLerp(r, r * 1.5f, d));
			}
			foreach (var x in sites)
			{
				if (x.Anchor == null)
					continue;
				Vector3 sp = x.Position;
				site = Mathf.Min(site, new Vector2(sp.x - p.x, sp.z - p.z).magnitude);
			}
			float b = 1f - Mathf.InverseLerp(400f, 700f, site);
			return fogProx = Mathf.Max(a, b);
		}

		private void OnDestroy()
		{
			Smoke.Restore();
			ClearMarkers();
			if (Current == this)
				Current = null;
		}

		private void EnsurePools()
		{
			if (pool.Count > 0)
				return;
			for (int i = 0; i < MaxShells; i++)
			{
				var sh = new Shell(transform, i);
				sh.OnBurst = OnShellBurst;
				pool.Add(sh);
			}
			for (int i = 0; i < AudioVoices; i++)
			{
				var go = new GameObject("FW_Voice_" + i);
				go.transform.SetParent(transform, false);
				var a = go.AddComponent<AudioSource>();
				a.playOnAwake = false;
				a.spatialBlend = 1f;
				a.dopplerLevel = 0f;
				a.rolloffMode = AudioRolloffMode.Logarithmic;
				a.spread = 30f;
				a.outputAudioMixerGroup = Fx.MixerGroup;
				go.AddComponent<AudioLowPassFilter>();
				voices.Add(a);
			}

			var amb = Fx.Sound("ambient", 0);
			if (amb != null)
			{
				var go = new GameObject("FW_Ambient");
				go.transform.SetParent(transform, false);
				ambient = go.AddComponent<AudioSource>();
				ambient.playOnAwake = false;
				ambient.loop = true;
				ambient.spatialBlend = 0f;		// kommt "von überall"
				ambient.clip = amb;
				ambient.volume = 0f;
				ambient.outputAudioMixerGroup = Fx.MixerGroup;
				ambientLowPass = go.AddComponent<AudioLowPassFilter>();
				ambientLowPass.cutoffFrequency = 22000f;
			}
			Main.Log($"Pools: {MaxShells} shells, {AudioVoices} voices, ambient {(ambient != null ? "yes" : "no")}");
		}

		// =========================
		// UPDATE
		// =========================
		private void Update()
		{
			var s = Main.Settings;
			var cam = Camera.main;
			TickMarkers();
			TickHotkeys();
			double m = 0, t = 0;
			int key = 0;
			bool test = false;
			bool on = Main.ModEnabled && cam != null && Schedule.Night(s, out m, out t, out key, out test);
			if (on)
				lastOnTime = Time.unscaledTime;
			else if (wasActive && Main.ModEnabled && Time.unscaledTime - lastOnTime < 3f)
			{
				// kurz kein Feuerwerk (z. B. Spieluhr einen Frame unlesbar) → nichts zurücksetzen, nur weiterlaufen lassen
				TickShells(Time.deltaTime);
				TickMuffle(cam);
				TickSounds();
				return;
			}
			if (!on)
			{
				if (wasActive)
				{
					wasActive = false;
					Main.Info("Fireworks: finished (" + Schedule.Describe(s) + ")");
				}
				TickShells(Time.deltaTime);
				TickMuffle(cam);
				TickSounds();
				TickAmbient(0f);
				pending.Clear();
				lastSecond = long.MinValue;
				lastMinute = double.NaN;
				return;
			}

			if (!wasActive || key != nightKey)
			{
				wasActive = true;
				nightKey = key;
				EnsurePools();
				pending.Clear();
				lastMinute = double.NaN;
				Main.Info($"Fireworks: started (m = {m:F1} min{(test ? ", test" : "")}; {Schedule.Describe(s)})");
				nextSiteRefresh = 0f;
			}

			Vector3 camPos = cam!.transform.position;
			if (Time.unscaledTime >= nextSiteRefresh || siteRevision != LaunchSites.Revision)
			{
				siteRevision = LaunchSites.Revision;
				nextSiteRefresh = Time.unscaledTime + 5f;
				RefreshSites(camPos, s.radiusKm * 1000f);
				RebuildPreLaunches(s);
			}

			bool paused = Time.timeScale < 0.01f;

			// Vorlauf (vor Mitternacht): vereinzelte Raketen, wenn ihr Zeitpunkt überschritten wird
			if (!paused && !double.IsNaN(lastMinute) && m >= lastMinute && m - lastMinute < 2.0)
			{
				foreach (var pl in preLaunches)
				{
					if (pl.M > lastMinute && pl.M <= m && pl.Site.Anchor != null)
						Launch(pl.Site, pl.Hash, cam, s);
				}
			}
			lastMinute = m;

			// Hauptteil: neue Sekunden einplanen (nicht nachholen, wenn lange nichts lief)
			float strength = Schedule.Strength(m, s) * s.intensity;
			long sec = (long)Math.Floor(t);
			if (lastSecond == long.MinValue || sec - lastSecond > 5 || sec < lastSecond)
				lastSecond = sec - 1;
			while (lastSecond < sec)
			{
				lastSecond++;
				if (!paused)
					PlanSecond(lastSecond, strength);
			}

			// fällige Raketen starten
			for (int i = pending.Count - 1; i >= 0; i--)
			{
				if (pending[i].T > t)
					continue;
				var p = pending[i];
				pending.RemoveAt(i);
				if (p.Site.Anchor != null)
					Launch(p.Site, p.Hash, cam, s);
			}

			TickShells(Time.deltaTime);
			TickMuffle(cam);
			TickSounds();
			TickAmbient(Schedule.Ambient(m, s));

			// Debug: alle 10 s ein Zustandsbericht
			if (Main.DebugOn && Time.unscaledTime >= nextReport)
			{
				nextReport = Time.unscaledTime + 10f;
				Main.Log($"Status: m = {m:F1} min, strength {strength:F2}, sites {sites.Count}, pre {preLaunches.Count}, " +
					$"pending {pending.Count}, shells {active.Count}/{MaxShells}, smoke {Smoke.Level:F2}; {Schedule.Describe(s)}");
			}
		}

		// Vorlauf-Raketen aller Abschussorte in Reichweite (deterministisch aus Ort + Nacht)
		private struct PreLaunch
		{
			public double M;
			public Site Site;
			public uint Hash;
		}

		private readonly List<PreLaunch> preLaunches = new List<PreLaunch>();
		private readonly double[] preBuffer = new double[5];
		private int nightKey = int.MinValue;
		private float lastOnTime, nextReport;
		private double lastMinute = double.NaN;

		private void RebuildPreLaunches(FireworksSettings s)
		{
			preLaunches.Clear();
			foreach (var site in sites)
			{
				int n = Schedule.PreLaunches(site.Id, nightKey, s.minutesBefore, preBuffer);
				for (int i = 0; i < n; i++)
					preLaunches.Add(new PreLaunch { M = preBuffer[i], Site = site, Hash = Shell.Hash32(site.Id ^ unchecked((uint)nightKey), 200u + (uint)i) });
			}
		}

		// Editor ohne GUI (nur mit Debug-Log, Host/Einzelspieler): Strg+Umschalt+F setzen, +R entfernen, +M anzeigen
		private void TickHotkeys()
		{
			if (!Main.DebugOn || Mp.IsClient)
				return;
			try
			{
				bool mod = (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
					&& (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
				if (!mod)
					return;
				if (Input.GetKeyDown(KeyCode.F))
					LaunchSites.Add();
				else if (Input.GetKeyDown(KeyCode.R))
					LaunchSites.RemoveNear();
				else if (Input.GetKeyDown(KeyCode.M))
					SettingsGui.ShowSites = !SettingsGui.ShowSites;
			}
			catch { }
		}

		private void TickShells(float dt)
		{
			for (int i = active.Count - 1; i >= 0; i--)
			{
				if (!active[i].Tick(dt))
				{
					pool.Add(active[i]);
					active.RemoveAt(i);
				}
			}
			ActiveShells = active.Count;
		}

		// =========================
		// ABSCHUSSORTE (nur an Bahnhöfen, höchstens 1 km vom Stationsbüro)
		// =========================
		private void RefreshSites(Vector3 camPos, float radius)
		{
			sites.Clear();
			try
			{
				var fixedSites = LaunchSites.Current;
				bool auto = Main.Settings.autoSites;
				foreach (var st in StationController.allStations)
				{
					if (st == null)
						continue;
					Transform office = OfficeOf(st);
					Vector3 sp = office.position;
					if (new Vector2(sp.x - camPos.x, sp.z - camPos.z).magnitude > radius + 3000f)
						continue;

					string key = StationKey(st);
					uint baseId = StationId(key);

					// feste Abschussorte dieses Bahnhofs (Reihenfolge wie in der Datei → im MP überall dieselben Ids)
					uint n = 0;
					foreach (var f in fixedSites)
					{
						if (f.Station != key)
							continue;
						AddFixedSite(Shell.Hash32(baseId, 1000u + n), office, new Vector3(f.X, f.Y, f.Z), camPos, radius);
						n++;
					}
					if (n > 0 || !auto)
						continue;
					bool town = IsTown(st);
					if (Main.Settings.townsOnly && !town)
						continue;		// reines Industriegebiet → kein automatisches Feuerwerk
					float maxDist = town ? StationRadius - 80f : SmallStationRadius;		// ohne Stadt nur ein kleiner Umkreis

					// automatisch: Hauptort nahe dem Stationsbüro (etwas versetzt, nicht mitten auf den Gleisen)
					int firstAuto = sites.Count;
					AddSite(baseId, office, Shell.Rnd(baseId, 1) * 360f, 60f + Shell.Rnd(baseId, 2) * Mathf.Min(120f, maxDist * 0.3f), 1f, camPos, radius);
					// weitere Orte rund um den Bahnhof, alle innerhalb von 1 km
					for (uint k = 0; k < SitesPerStation; k++)
					{
						uint id = Shell.Hash32(baseId, 100 + k);
						// gleichmäßig verteilte Richtungen mit etwas Zufall; Stadt 150–920 m, ohne Stadt 120–400 m (+ max. 20 m Streuung)
						float angle = (k + 0.15f + Shell.Rnd(id, 1) * 0.7f) * (360f / SitesPerStation) + Shell.Rnd(baseId, 3) * 360f;
						float dist = Mathf.Min(150f, maxDist * 0.3f) + Shell.Rnd(id, 2) * (maxDist - Mathf.Min(150f, maxDist * 0.3f));
						AddSite(id, office, angle, dist, 0.6f, camPos, radius);
					}
					if (!town)
						for (int q = firstAuto; q < sites.Count; q++)
							sites[q].Small = true;
				}
			}
			catch (Exception e)
			{
				Main.Log("Sites: " + e.Message);
			}
			SiteCount = sites.Count;
			siteStations.Clear();
			siteStationRadius.Clear();
			foreach (var x in sites)
				if (x.Anchor != null && !siteStations.Contains(x.Anchor))
				{
					siteStations.Add(x.Anchor);
					siteStationRadius.Add(x.Small ? SmallStationRadius + 100f : StationRadius);
				}
		}

		private void AddFixedSite(uint id, Transform anchor, Vector3 offset, Vector3 camPos, float radius)
		{
			Vector3 p = anchor.position + offset;
			if (new Vector2(p.x - camPos.x, p.z - camPos.z).magnitude > radius)
				return;
			sites.Add(new Site { Id = id, Anchor = anchor, Offset = new Vector3(offset.x, 0f, offset.z), GroundDy = offset.y, Weight = 1f, Fixed = true });
		}

		// Stationsbüro: StationController.stationRange.stationCenterAnchor (falls vorhanden), sonst der Bahnhof selbst
		private static FieldInfo? rangeField, anchorField;
		private static bool officeSearched;

		internal static Transform OfficeOf(StationController st)
		{
			try
			{
				if (!officeSearched)
				{
					officeSearched = true;
					const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
					rangeField = typeof(StationController).GetField("stationRange", F);
					if (rangeField != null)
						anchorField = rangeField.FieldType.GetField("stationCenterAnchor", F);
					Main.Info($"Station office anchor: {(anchorField != null ? "stationRange.stationCenterAnchor" : "station transform")}");
				}
				if (rangeField != null && anchorField != null)
				{
					var range = rangeField.GetValue(st);
					if (range != null && anchorField.GetValue(range) is Transform tr && tr != null)
						return tr;
				}
			}
			catch { }
			return st.transform;
		}

		/// <summary>Kürzel des Bahnhofs (Yard-ID, z. B. "HB"), sonst der Objektname.</summary>
		internal static string StationKey(StationController st)
		{
			try { return st.stationInfo != null && !string.IsNullOrEmpty(st.stationInfo.YardID) ? st.stationInfo.YardID : st.name; }
			catch { return st.name; }
		}

		// Stationsname (StationInfo.Name, per Reflection), z. B. "Harbor and Town", "City West"
		private static System.Reflection.MemberInfo? nameMember;
		private static bool nameSearched;

		internal static string StationName(StationController st)
		{
			try
			{
				var info = st.stationInfo;
				if (info == null)
					return st.name;
				if (!nameSearched)
				{
					nameSearched = true;
					const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
					nameMember = (MemberInfo?)info.GetType().GetField("Name", F) ?? info.GetType().GetProperty("Name", F);
				}
				object? v = nameMember is FieldInfo fi ? fi.GetValue(info) : nameMember is PropertyInfo pi ? pi.GetValue(info, null) : null;
				return v is string s && s.Length > 0 ? s : st.name;
			}
			catch { return st.name; }
		}

		/// <summary>Stadt/Ort: "City", "Town" oder "Factory" im Namen (Name unbekannt → zählt als Ort, damit nichts ausfällt).</summary>
		internal static bool IsTown(StationController st)
		{
			string n = StationName(st);
			if (string.IsNullOrEmpty(n) || n == st.name && nameMember == null)
				return true;
			return n.IndexOf("City", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Town", StringComparison.OrdinalIgnoreCase) >= 0
				|| n.IndexOf("Factory", StringComparison.OrdinalIgnoreCase) >= 0;		// große Fabrik-Bahnhöfe mit Stadt
		}

		/// <summary>Für den Tooltip: Kürzel der Bahnhöfe, die als Stadt/Ort zählen.</summary>
		internal static string TownList()
		{
			try
			{
				if (StationController.allStations == null)
					return "–";
				var keys = new List<string>();
				foreach (var st in StationController.allStations)
					if (st != null && IsTown(st))
						keys.Add(StationKey(st));
				keys.Sort(StringComparer.Ordinal);
				return keys.Count > 0 ? string.Join(", ", keys) : "–";
			}
			catch { return "–"; }
		}

		internal static StationController? FindStation(string key)
		{
			if (StationController.allStations == null)
				return null;
			foreach (var st in StationController.allStations)
				if (st != null && StationKey(st) == key)
					return st;
			return null;
		}

		private static uint StationId(string key)
		{
			unchecked
			{
				uint h = 2166136261u;
				foreach (char c in key)
					h = (h ^ c) * 16777619u;
				return h;
			}
		}

		private void AddSite(uint id, Transform anchor, float angleDeg, float dist, float weight, Vector3 camPos, float radius)
		{
			float a = angleDeg * Mathf.Deg2Rad;
			var off = new Vector3(Mathf.Sin(a) * dist, 0f, Mathf.Cos(a) * dist);
			Vector3 p = anchor.position + off;
			if (new Vector2(p.x - camPos.x, p.z - camPos.z).magnitude > radius)
				return;
			var site = new Site { Id = id, Anchor = anchor, Offset = off, Weight = weight };
			// Bodenhöhe (einmal pro Aktualisierung)
			if (Physics.Raycast(p + Vector3.up * 2500f, Vector3.down, out var hit, 6000f, ~0, QueryTriggerInteraction.Ignore))
			{
				site.GroundDy = hit.point.y - anchor.position.y;
				if (site.GroundDy < -6f)
					return;		// deutlich unter dem Bahnhof (z. B. Grund eines Hafenbeckens) → kein Abschussort
			}
			sites.Add(site);
		}

		// =========================
		// PLANUNG (deterministisch)
		// =========================
		private void PlanSecond(long second, float strength)
		{
			if (strength <= 0f)
				return;
			uint sec = unchecked((uint)second ^ (uint)(second >> 32));
			foreach (var site in sites)
			{
				uint h = Shell.Hash32(site.Id, sec);
				float rate = BaseRate * site.Weight * strength;
				int n = Mathf.FloorToInt(rate);
				if (Shell.Rnd(h, 1) < rate - n)
					n++;
				n = Mathf.Min(n, 6);
				for (int j = 0; j < n; j++)
				{
					uint hj = Shell.Hash32(h, 10u + (uint)j);
					// WICHTIG: double rechnen – long + float wäre float und bei ~1,8 Mrd. Sekunden auf 128 s genau (Wellen!)
					pending.Add(new Pending { T = second + (double)Shell.Rnd(hj, 2), Site = site, Hash = hj });
				}
			}
		}

		// =========================
		// START EINER RAKETE
		// =========================
		private static readonly Color[] Palette =
		{
			new Color(1f, 0.15f, 0.12f),	// rot
			new Color(0.2f, 1f, 0.3f),		// grün
			new Color(0.25f, 0.45f, 1f),	// blau
			new Color(1f, 0.8f, 0.3f),		// gold
			new Color(0.95f, 0.95f, 1f),	// silber
			new Color(0.75f, 0.3f, 1f),		// violett
			new Color(1f, 0.5f, 0.1f),		// orange
			new Color(0.2f, 0.95f, 1f),		// türkis
			new Color(1f, 0.3f, 0.7f),		// pink
		};

		private void Launch(Site site, uint h, Camera cam, FireworksSettings s)
		{
			if (pool.Count == 0)
				return;		// zu viel los → diese Rakete fällt aus

			Vector3 camPos = cam.transform.position;
			float scatter = site.Fixed ? 8f : 40f;		// feste Orte: genau dort (kleine Streuung)
			Vector3 ground = site.Position + new Vector3((Shell.Rnd(h, 3) - 0.5f) * scatter, 0.5f, (Shell.Rnd(h, 4) - 0.5f) * scatter);
			float height = (site.Weight >= 1f ? 170f : 130f) + Shell.Rnd(h, 5) * 110f;
			float dist = Vector3.Distance(camPos, ground);
			float burstDist = Vector3.Distance(camPos, ground + Vector3.up * height);

			// Größe der Explosion: zufällig zwischen 25 % und 100 %
			float burstScale = 0.25f + 0.75f * Shell.Rnd(h, 13);

			// hinter der Sichtweite der Kamera: maßstäblich verkleinert näher heransetzen (Platz für Explosion ~300 m)
			float visLimit = Mathf.Max(800f, cam.farClipPlane * 0.9f - 300f);
			float proxy = burstDist > visLimit ? visLimit / burstDist : 1f;
			Vector3 origin = proxy < 1f ? camPos + (ground - camPos) * proxy : ground;

			// weit weg: weniger Sterne (man sieht den Unterschied nicht, spart Leistung)
			float countScale = Mathf.Lerp(1f, 0.45f, Mathf.InverseLerp(3000f, 15000f, dist));

			var sh = pool[pool.Count - 1];
			pool.RemoveAt(pool.Count - 1);
			active.Add(sh);

			float pick = Shell.Rnd(h, 6);
			BurstType type = pick < 0.28f ? BurstType.Peony
				: pick < 0.48f ? BurstType.Chrysanthemum
				: pick < 0.62f ? BurstType.Ring
				: pick < 0.76f ? BurstType.Willow
				: pick < 0.90f ? BurstType.Crackle
				: BurstType.Palm;
			Color a = Palette[(int)(Shell.Hash32(h, 7) % (uint)Palette.Length)];
			Color b = Shell.Rnd(h, 8) < 0.35f ? Palette[(int)(Shell.Hash32(h, 9) % (uint)Palette.Length)] : a;

			int lightsOn = 0;
			foreach (var x in active)
				if (x.HasLight) lightsOn++;
			bool withLight = s.lights && lightsOn < MaxLights && dist < 4500f && proxy >= 1f;

			float sizeScale = Mathf.Clamp(dist / 1500f, 1f, 3f);		// ab 1,5 km wachsen die Sterne mit (bis ×3)
			sh.Launch(origin, height, type, a, b, h, withLight, sizeScale, burstScale, proxy, countScale, ground, dist);

			// Abschuss: Zischen oder Pfeifen (nur in der Nähe hörbar)
			if (dist < NearSoundDist)
			{
				bool whistle = Shell.Rnd(h, 11) < 0.45f && Fx.Has("whistle");
				QueueSound(whistle ? "whistle" : "launch", h, ground, dist, whistle ? 0.6f : 0.5f, 20f, 0f, 1f);
			}
		}

		private void OnShellBurst(Shell sh, Vector3 at)
		{
			var cam = Camera.main;
			if (cam == null)
				return;
			// Schall kommt vom echten Ort (bei verkleinerten Fern-Explosionen nicht vom Stellvertreter)
			Vector3 real = sh.RealBurstPosition;
			float dist = Vector3.Distance(cam.transform.position, real);
			float size = sh.BurstScale;

			// Hintergrund mitziehen
			ambientActivity += 0.12f * size / (1f + dist / 2500f);

			if (dist > SoundMaxDist)
				return;
			float vol = Mathf.Lerp(0.55f, 1f, size);
			float pitch = Mathf.Lerp(1.15f, 0.9f, size);		// kleine Explosionen klingen heller

			// bis 500 m: Einzelsounds, darüber: ferner Knall mit Echo (dazwischen ±100 m überblendet)
			float nearW = 1f - Mathf.InverseLerp(NearSoundDist - NearFade, NearSoundDist + NearFade, dist);
			float farW = 1f - nearW;

			if (nearW > 0.01f)
			{
				// kleine Explosionen: oft ein heller Knall ("pop") statt des großen Donners
				bool pop = size < 0.5f && Fx.Has("pop") && Shell.Rnd(sh.Hash, 15) < 0.7f;
				QueueSound(pop ? "pop" : "boom", sh.Hash, real, dist, (pop ? vol * 0.9f : vol) * nearW, Mathf.Lerp(90f, 200f, size), 0f, pitch);
				if (sh.Type == BurstType.Crackle)
				{
					QueueSound("crackle", sh.Hash ^ 0x5bd1e995u, real, dist, 0.7f * vol * nearW, 100f, 0.8f, 1f);
					// dazu ein paar einzelne Knaller hinterher
					if (Fx.Has("pop"))
						for (uint i = 0; i < 3; i++)
							if (Shell.Rnd(sh.Hash, 40u + i) < 0.6f)
								QueueSound("pop", Shell.Hash32(sh.Hash, 50u + i), real, dist, 0.45f * vol * nearW, 60f, 0.9f + Shell.Rnd(sh.Hash, 60u + i) * 1.2f, 1.1f);
				}
			}
			if (farW > 0.01f)
				QueueSound(Fx.Has("boomfar") ? "boomfar" : "boom", sh.Hash, real, dist,
					vol * farW * (1f - Mathf.InverseLerp(SoundMaxDist - 500f, SoundMaxDist, dist)), Mathf.Lerp(90f, 200f, size), 0f, pitch);
		}

		// =========================
		// SOUND (mit Schallverzögerung und dumpferem Klang in der Ferne)
		// =========================
		private void QueueSound(string kind, uint h, Vector3 at, float dist, float vol, float minDist, float extraDelay, float pitchMul)
		{
			if (Main.LocalSettings.volume <= 0.001f || dist > SoundMaxDist)
				return;
			var clip = Fx.Sound(kind, h);
			if (clip == null)
				return;
			if (pendingSounds.Count > 400)
				return;		// Sicherheitsgrenze
			pendingSounds.Add(new PendingSound
			{
				At = Time.unscaledTime + dist / SpeedOfSound + extraDelay,
				Clip = clip,
				Pos = at,
				Dist = dist,
				Volume = vol,
				MinDist = minDist,
				Pitch = (0.88f + Shell.Rnd(h, 12) * 0.24f) * pitchMul		// jede Rakete klingt etwas anders
			});
		}

		private void TickSounds()
		{
			if (pendingSounds.Count == 0)
				return;
			float now = Time.unscaledTime;
			float volume = Main.LocalSettings.volume;
			int free = 0;
			for (int i = pendingSounds.Count - 1; i >= 0; i--)
			{
				var p = pendingSounds[i];
				if (p.At > now)
					continue;
				pendingSounds.RemoveAt(i);
				if (now - p.At > 0.5f || volume <= 0.001f)
					continue;		// zu spät (Ruckler, Pause) → weglassen

				// freie Stimme suchen
				AudioSource? a = null;
				int vi = -1;
				for (int v = free; v < voices.Count; v++)
				{
					if (!voices[v].isPlaying) { a = voices[v]; vi = v; free = v + 1; break; }
				}
				if (a == null)
					continue;		// alle Stimmen belegt → dieser Knall fällt weg

				a.transform.position = p.Pos;
				a.clip = p.Clip;
				voiceBaseVol[vi] = Mathf.Clamp01(p.Volume * volume);
				voiceBaseCut[vi] = Mathf.Lerp(20000f, 900f, Mathf.Clamp01(p.Dist / SoundMaxDist));		// je weiter, desto dumpfer
				a.volume = voiceBaseVol[vi] * MuffleVolume;
				a.minDistance = p.MinDist;
				a.maxDistance = SoundMaxDist;
				a.pitch = p.Pitch;
				var lp = a.GetComponent<AudioLowPassFilter>();
				if (lp != null)
					lp.cutoffFrequency = Mathf.Min(voiceBaseCut[vi], MuffleCutoff);
				a.Play();
			}
		}

		// =========================
		// MARKIERUNGEN (Editor): leuchtende Säule über jedem festen Abschussort
		// =========================
		private readonly List<GameObject> markers = new List<GameObject>();
		private int markerRevision = -1;
		private Material? markerMat;

		private void TickMarkers()
		{
			bool show = Main.ModEnabled && Main.DebugOn && SettingsGui.ShowSites;
			if (!show)
			{
				if (markers.Count > 0)
					ClearMarkers();
				markerRevision = -1;
				return;
			}
			if (markerRevision == LaunchSites.Revision && markers.Count > 0)
				return;
			markerRevision = LaunchSites.Revision;
			ClearMarkers();

			if (markerMat == null)
			{
				markerMat = new Material(Fx.Additive) { name = "Fireworks.Marker" };
				var c = new Color(0.2f, 1f, 0.35f, 0.6f);
				if (markerMat.HasProperty("_TintColor")) markerMat.SetColor("_TintColor", c);
				if (markerMat.HasProperty("_Color")) markerMat.SetColor("_Color", c);
			}
			foreach (var f in LaunchSites.Current)
			{
				var st = FindStation(f.Station);
				if (st == null)
					continue;
				Transform office = OfficeOf(st);
				var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
				go.name = "FW_SiteMarker_" + f.Station;
				var col = go.GetComponent<Collider>();
				if (col != null)
					Destroy(col);
				var r = go.GetComponent<Renderer>();
				if (r != null)
				{
					r.sharedMaterial = markerMat;
					r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
					r.receiveShadows = false;
				}
				// am Stationsbüro aufhängen → zieht bei der Ursprungs-Verschiebung mit
				go.transform.SetParent(office, false);
				go.transform.position = office.position + new Vector3(f.X, f.Y + 20f, f.Z);
				go.transform.rotation = Quaternion.identity;
				go.transform.localScale = Vector3.one;
				go.transform.localScale = new Vector3(1.2f / Mathf.Max(0.001f, go.transform.lossyScale.x), 20f / Mathf.Max(0.001f, go.transform.lossyScale.y), 1.2f / Mathf.Max(0.001f, go.transform.lossyScale.z));
				markers.Add(go);
			}
			Main.Log($"Site markers: {markers.Count}");
		}

		private void ClearMarkers()
		{
			foreach (var go in markers)
				if (go != null)
					Destroy(go);
			markers.Clear();
		}

		// 1 bis 1500 m vom nächsten Bahnhof mit Feuerwerk, dann bis 2000 m auf 0
		private float StationProximity()
		{
			var cam = Camera.main;
			if (cam == null || siteStations.Count == 0)
				return 0f;
			Vector3 p = cam.transform.position;
			float best = float.MaxValue;
			foreach (var tr in siteStations)
			{
				if (tr == null)
					continue;
				Vector3 o = tr.position;
				best = Mathf.Min(best, new Vector2(o.x - p.x, o.z - p.z).magnitude);
			}
			return 1f - Mathf.InverseLerp(AmbientMaxDist - 500f, AmbientMaxDist, best);
		}

		// =========================
		// GEDÄMPFTER KLANG IN GESCHLOSSENEN RÄUMEN (Führerstand, Gebäude)
		// =========================
		// Normalerweise dämpft das Spiel selbst: alle Sounds laufen über AudioManager.railWheelGroup (Fx.FindMixerGroup).
		// Nur falls die Gruppe nicht gefunden wird, eigene Erkennung: alle 0,25 s: kurze Strahlen von der Kamera nach oben und in 8 Richtungen (4 m). Dach darüber und die meisten
		// Seiten zu → drinnen: alle Feuerwerks-Sounds dumpfer (Tiefpass ~800 Hz) und leiser (55 %). Weich überblendet.
		private readonly float[] voiceBaseVol = new float[AudioVoices];
		private readonly float[] voiceBaseCut = new float[AudioVoices];
		private float muffle, nextMuffleCheck;
		private bool enclosed;
		private float MuffleVolume => Mathf.Lerp(1f, 0.55f, muffle);
		private float MuffleCutoff => Mathf.Lerp(22000f, 800f, muffle);
		private static readonly RaycastHit[] rayHits = new RaycastHit[16];

		private AudioMixerGroup? appliedGroup;

		private void TickMuffle(Camera? cam)
		{
			// Mischpult-Gruppe des Spiels (railWheelGroup) übernehmen, sobald gefunden – dann dämpft das Spiel selbst
			Fx.FindMixerGroup();
			if (Fx.MixerGroup != null && Fx.MixerGroup != appliedGroup)
			{
				appliedGroup = Fx.MixerGroup;
				foreach (var v in voices)
					v.outputAudioMixerGroup = appliedGroup;
				if (ambient != null)
					ambient.outputAudioMixerGroup = appliedGroup;
			}
			if (Fx.GameMuffles)
			{
				cam = null;			// eigene Erkennung nicht nötig
				enclosed = false;
			}

			if (cam != null && Time.unscaledTime >= nextMuffleCheck)
			{
				nextMuffleCheck = Time.unscaledTime + 0.25f;
				enclosed = IsEnclosed(cam.transform);
			}
			float target = enclosed ? 1f : 0f;
			float before = muffle;
			muffle = Mathf.MoveTowards(muffle, target, Time.unscaledDeltaTime * 4f);		// ~0,25 s Übergang (Tür auf/zu)
			if (Mathf.Abs(muffle - before) < 1e-4f)
				return;
			// laufende Sounds nachführen
			for (int v = 0; v < voices.Count; v++)
			{
				var a = voices[v];
				if (!a.isPlaying)
					continue;
				a.volume = voiceBaseVol[v] * MuffleVolume;
				var lp = a.GetComponent<AudioLowPassFilter>();
				if (lp != null)
					lp.cutoffFrequency = Mathf.Min(voiceBaseCut[v], MuffleCutoff);
			}
		}

		private static bool IsEnclosed(Transform cam)
		{
			try
			{
				var cc = cam.GetComponentInParent<CharacterController>();
				Vector3 o = cam.position;
				if (!Hit(o, Vector3.up, 4f, cc))
					return false;		// kein Dach → draußen
				int walls = 0;
				for (int i = 0; i < 8; i++)
				{
					float ang = i * 45f * Mathf.Deg2Rad;
					if (Hit(o, new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang)), 4f, cc))
						walls++;
				}
				return walls >= 6;
			}
			catch { return false; }
		}

		// Treffer, der nicht zum Spieler selbst gehört (Spieler-Kapsel ignorieren)
		private static bool Hit(Vector3 from, Vector3 dir, float dist, CharacterController? cc)
		{
			int n = Physics.RaycastNonAlloc(from, dir, rayHits, dist, ~0, QueryTriggerInteraction.Ignore);
			for (int i = 0; i < n; i++)
			{
				var c = rayHits[i].collider;
				if (c == null)
					continue;
				if (cc != null && (c == cc || c.transform.IsChildOf(cc.transform)))
					continue;
				return true;
			}
			return false;
		}

		// Hintergrund: Feuerwerk aus der Ferne, Lautstärke folgt dem, was ringsum los ist
		private void TickAmbient(float curve)
		{
			if (ambient == null)
				return;
			float dt = Time.unscaledDeltaTime;
			ambientActivity *= Mathf.Exp(-dt / 6f);
			// erst ab Mitternacht (curve), folgt dem Feuerwerk ringsum, nur bis 2 km vom nächsten Bahnhof mit Feuerwerk
			float target = curve > 0f ? curve * Mathf.Clamp01(0.4f + ambientActivity) * 0.55f * Main.LocalSettings.volume * StationProximity() : 0f;
			ambientBase = Mathf.MoveTowards(ambientBase, Mathf.Min(1f, target), dt * 0.15f);
			ambient.volume = ambientBase * MuffleVolume;
			if (ambientLowPass != null)
				ambientLowPass.cutoffFrequency = MuffleCutoff;
			if (ambient.volume > 0.001f)
			{
				if (!ambient.isPlaying)
				{
					ambient.time = UnityEngine.Random.Range(0f, Mathf.Max(0f, ambient.clip.length - 1f));
					ambient.Play();
				}
			}
			else if (ambient.isPlaying)
			{
				ambient.Stop();
			}
		}
	}
}
