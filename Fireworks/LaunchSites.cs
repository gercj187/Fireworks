//FILE:		LaunchSites.cs

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;

namespace Fireworks
{
	// =========================
	// FESTE ABSCHUSSORTE (sites.json)
	// =========================
	// Pro Bahnhof beliebig viele feste Abschussorte, z. B. in Wohngegenden. Gespeichert relativ zum Stationsbüro des
	// Bahnhofs (Yard-ID + Versatz x/y/z in Metern) → unabhängig von der Ursprungs-Verschiebung des Spiels und im
	// Multiplayer bei allen gleich. Die Datei liegt im Mod-Ordner (UTF-8 ohne BOM) und kann von Hand bearbeitet oder mit
	// dem Editor im Spiel (Debug-Bereich der Einstellungen) gefüllt werden: hinstellen → "Abschussort hier setzen".
	//
	// Bahnhöfe mit festen Orten nutzen NUR diese. Bahnhöfe ohne feste Orte bekommen – wenn "Automatische Abschussorte"
	// an ist – die automatisch verteilten Orte (höchstens 1 km vom Stationsbüro).
	//
	// Multiplayer: Es gelten die Orte des Hosts (werden mit den Einstellungen übertragen).
	public sealed class FixedSite
	{
		public string Station = "";		// Yard-ID, z. B. "HB"
		public float X, Y, Z;			// Versatz zum Stationsbüro (Meter, Weltachsen)
		public string? Note;			// freie Notiz (nur für dich)
	}

	internal sealed class SitesFile
	{
		public int Version = 1;
		public List<FixedSite> Sites = new List<FixedSite>();
	}

	internal static class LaunchSites
	{
		private static List<FixedSite> local = new List<FixedSite>();
		private static List<FixedSite>? host;
		private static string filePath = "";

		/// <summary>Erhöht sich bei jeder Änderung (Feuerwerk und Markierungen bauen sich dann neu auf).</summary>
		public static int Revision { get; private set; }

		/// <summary>Gültige Orte: MP-Client = die des Hosts, sonst die eigenen.</summary>
		public static List<FixedSite> Current => Mp.IsClient && host != null ? host : local;

		// =========================
		// DATEI
		// =========================
		public static void Load(string modPath)
		{
			filePath = Path.Combine(modPath, "sites.json");
			local = new List<FixedSite>();
			try
			{
				if (File.Exists(filePath))
				{
					string json = File.ReadAllText(filePath, new UTF8Encoding(false)).TrimStart('﻿');
					var f = JsonConvert.DeserializeObject<SitesFile>(json);
					if (f != null && f.Sites != null)
						local = f.Sites.Where(s => s != null && !string.IsNullOrEmpty(s.Station)).ToList();
				}
				Main.Info($"Fixed launch sites: {local.Count} ({local.Select(s => s.Station).Distinct().Count()} stations)");
			}
			catch (Exception e)
			{
				Main.Warn("sites.json could not be read: " + e.Message);
			}
			Revision++;
		}

		private static void Save()
		{
			try
			{
				var f = new SitesFile { Sites = local };
				string json = JsonConvert.SerializeObject(f, Formatting.Indented,
					new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore });
				File.WriteAllText(filePath, json, new UTF8Encoding(false));		// OHNE BOM
			}
			catch (Exception e)
			{
				Main.Warn("sites.json could not be written: " + e.Message);
			}
		}

		private static void Changed()
		{
			Save();
			Revision++;
			Mp.BroadcastSettings();		// Host: Clients bekommen die neuen Orte
		}

		// =========================
		// EDITOR (nur Host/Einzelspieler)
		// =========================
		/// <summary>Nächster Bahnhof zur Kamera: Kürzel, Entfernung (waagerecht) zum Stationsbüro, Anzahl fester Orte dort.</summary>
		public static bool NearestStation(out StationController? station, out string key, out float dist, out int count)
		{
			station = null;
			key = "";
			dist = 0f;
			count = 0;
			var cam = Camera.main;
			if (cam == null || StationController.allStations == null)
				return false;
			Vector3 p = cam.transform.position;
			float best = float.MaxValue;
			foreach (var st in StationController.allStations)
			{
				if (st == null)
					continue;
				Vector3 o = FireworksController.OfficeOf(st).position;
				float d = new Vector2(o.x - p.x, o.z - p.z).magnitude;
				if (d < best)
				{
					best = d;
					station = st;
				}
			}
			if (station == null)
				return false;
			key = FireworksController.StationKey(station);
			dist = best;
			string k = key;
			count = local.Count(s => s.Station == k);
			return true;
		}

		/// <summary>Abschussort an der Stelle setzen, an der du stehst (Boden unter der Kamera), zum nächsten Bahnhof.</summary>
		public static string Add()
		{
			var cam = Camera.main;
			if (cam == null || !NearestStation(out var st, out string key, out float dist, out _) || st == null)
				return "no station";

			Vector3 ground = GroundBelow(cam.transform);
			Vector3 o = FireworksController.OfficeOf(st).position;
			var site = new FixedSite { Station = key, X = Round(ground.x - o.x), Y = Round(ground.y - o.y), Z = Round(ground.z - o.z) };
			local.Add(site);
			Changed();
			string msg = $"Launch site added: {key} #{local.Count(s => s.Station == key)} ({dist:F0} m from station office)";
			Main.Info(msg);
			return msg;
		}

		/// <summary>Nächsten festen Abschussort im Umkreis von 40 m entfernen.</summary>
		public static string RemoveNear()
		{
			var cam = Camera.main;
			if (cam == null)
				return "";
			Vector3 p = cam.transform.position;
			FixedSite? best = null;
			float bestD = 40f;
			foreach (var s in local)
			{
				if (!TryWorldPosition(s, out Vector3 w))
					continue;
				float d = new Vector2(w.x - p.x, w.z - p.z).magnitude;
				if (d < bestD)
				{
					bestD = d;
					best = s;
				}
			}
			if (best == null)
				return "";
			local.Remove(best);
			Changed();
			string msg = $"Launch site removed: {best.Station} ({bestD:F0} m away)";
			Main.Info(msg);
			return msg;
		}

		/// <summary>Weltposition eines festen Orts (Stationsbüro + Versatz); false, wenn der Bahnhof nicht gefunden wird.</summary>
		public static bool TryWorldPosition(FixedSite s, out Vector3 pos)
		{
			pos = default;
			var st = FireworksController.FindStation(s.Station);
			if (st == null)
				return false;
			pos = FireworksController.OfficeOf(st).position + new Vector3(s.X, s.Y, s.Z);
			return true;
		}

		// Boden unter dem Spieler: erster Treffer nach unten, der nicht zum Spieler selbst gehört
		private static Vector3 GroundBelow(Transform cam)
		{
			Vector3 from = cam.position + Vector3.up * 0.5f;
			var root = cam.root;
			var hits = Physics.RaycastAll(from, Vector3.down, 50f, ~0, QueryTriggerInteraction.Ignore);
			float best = float.MaxValue;
			Vector3 result = cam.position - Vector3.up * 1.7f;		// Ersatz: Augenhöhe abziehen
			foreach (var h in hits)
			{
				if (h.collider == null || h.transform.root == root)
					continue;
				if (h.distance < best)
				{
					best = h.distance;
					result = h.point;
				}
			}
			return result;
		}

		private static float Round(float v) => Mathf.Round(v * 10f) / 10f;

		// =========================
		// MULTIPLAYER (Host → Clients, hängt am Einstellungs-Paket)
		// =========================
		public static void WriteSync(BinaryWriter w)
		{
			w.Write(local.Count);
			foreach (var s in local)
			{
				w.Write(s.Station);
				w.Write(s.X);
				w.Write(s.Y);
				w.Write(s.Z);
			}
		}

		public static void ReadSync(BinaryReader r)
		{
			int n = r.ReadInt32();
			var list = new List<FixedSite>(Math.Max(0, Math.Min(n, 10000)));
			for (int i = 0; i < n; i++)
				list.Add(new FixedSite { Station = r.ReadString(), X = r.ReadSingle(), Y = r.ReadSingle(), Z = r.ReadSingle() });
			host = list;
			Revision++;
		}

		public static void ResetHost()
		{
			if (host == null)
				return;
			host = null;
			Revision++;
		}
	}
}
