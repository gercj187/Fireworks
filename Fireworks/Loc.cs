//FILE:		Loc.cs

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using DV.Localization;
using Newtonsoft.Json.Linq;

namespace Fireworks
{
	// =========================
	// MEHRSPRACHIGKEIT (wie LongerLoadingDelay / CareerRework)
	// =========================
	// Sprache = Spielsprache (I2 über LocalizationAPI.CC). Alle 26 Spielsprachen sind eingebaut.
	// Eigene Texte: <Mod-Ordner>/lang/<code>.json  →  { "key": "Text", ... }  (UTF-8 ohne BOM)
	// Fehlende Keys fallen auf Englisch zurück.
	public static class Loc
	{
		private static readonly Dictionary<string, Dictionary<string, string>> langs = new(StringComparer.OrdinalIgnoreCase)
		{
			["en"] = new()
			{
					["gui.mp.client"] = "Multiplayer: settings come from the host",
					["gui.mp.client.text"] = "The fireworks settings and the time of the show come from the host, so everyone sees the same fireworks. Only the volume is your own.",
					["gui.title"] = "New Year's Eve fireworks",
					["tip.title"] = "<b>Fireworks</b>\nOn the real New Year's Eve and every few in-game days there are fireworks over the towns – visible from far away. Before midnight only single rockets, from midnight the big show, then fewer and fewer until 03:00. With coloured light, sound and smoke.\n\nNext New Year's Eve: {0} – {1}\nNext fireworks night (game time): {2}\nRockets in the air: {3} · sounds: {4}",
					["gui.intensity"] = "Amount of fireworks",
					["tip.intensity"] = "<b>Amount of fireworks</b>\nHow many rockets go up. The biggest show is right after midnight.\n\nNow: x{0}",
					["gui.before"] = "Start before midnight",
					["tip.before"] = "<b>Start before midnight</b>\nFrom this many minutes before midnight, single rockets go up here and there. The big show starts exactly at midnight.\n• 0 min: nothing before midnight\n\nNow: {0} min",
					["gui.after"] = "End after midnight",
					["tip.after"] = "<b>End after midnight</b>\nThe big show lasts this many minutes after midnight. After that there are fewer and fewer rockets until 03:00. The fireworks background noise fades out until {1} min after midnight.\n\nNow: {0} min",
					["gui.radius"] = "Range",
					["tip.radius"] = "<b>Range</b>\nThe fireworks of all towns up to this distance from you are shown. At 15 km you can also see the fireworks of the neighbouring town.\n• More range = more rockets at the same time (more demanding)\n\nNow: {0} km",
					["gui.gamenights"] = "Fireworks nights (game time)",
					["tip.gamenights"] = "<b>Fireworks nights (game time)</b>\nIn addition to the real New Year's Eve, there is a fireworks night every few in-game days at all stations:\n• Start 22:00 game time, highlight at 00:00, end 03:00\n• The next night is chosen at random between minimum and maximum days\n\nNext fireworks night: {0}",
					["gui.daysmin"] = "Fireworks days – minimum",
					["tip.daysmin"] = "<b>Fireworks days – minimum</b>\nBesides the real New Year's Eve there is a fireworks night every few in-game days (same times, in game time). At least this many in-game days pass between two of them; the next one is chosen at random between minimum and maximum.\n\nNow: {0} days (random between {0} and {1})\nNext fireworks night: {2}",
					["gui.daysmax"] = "Fireworks days – maximum",
					["tip.daysmax"] = "<b>Fireworks days – maximum</b>\nAt most this many in-game days pass between two fireworks nights; the next one is chosen at random between minimum and maximum.\n\nNow: {0} days (random between {1} and {0})\nNext fireworks night: {2}",
					["tip.gn.in"] = "in {0} game days",
					["tip.gn.tonight"] = "tonight (game time)",
					["tip.gn.unknown"] = "unknown (game clock not available)",
					["gui.lights"] = "Coloured light",
					["tip.lights"] = "<b>Coloured light</b>\nEach explosion briefly lights up the landscape, trains and buildings in its colour.",
					["gui.smoke"] = "Fog from fireworks",
					["tip.smoke"] = "<b>Fog from fireworks</b>\nFrom midnight the smoke makes the fog thicker and thicker – this value is reached at the end of the main show. After that it clears again together with the fireworks background noise.\n• Only in the towns with fireworks (approx. 1 km around the station) – from a hill outside you keep a clear view\n• Leaving the town, the fog clears gradually\n• 25 %: light haze · 75 %: thick smoke\n\nNow: {0} % · current: {1} %",
					["gui.autosites"] = "Automatic launch sites",
					["tip.autosites"] = "<b>Automatic launch sites</b>\nStations without fixed launch sites (sites.json) get automatically placed sites within 1 km of the station office.\n• On: every station has fireworks\n• Off: only stations with fixed launch sites have fireworks",
					["gui.townsonly"] = "Only towns and cities",
					["tip.townsonly"] = "<b>Only towns and cities</b>\nFireworks only at stations with \"City\", \"Town\" or \"Factory\" in their name – pure industrial areas stay dark.\n• On: only towns and cities\n• Off: all stations\n\nTowns/cities: {0}",
					["gui.sites.show"] = "Show launch sites",
					["tip.sites.show"] = "<b>Show launch sites</b>\nShows a glowing green column above every fixed launch site.\n\nFixed launch sites: {0} (file: {1} in the mod folder)",
					["gui.sites.add"] = "Set launch site here",
					["tip.sites.add"] = "<b>Set launch site here</b>\nAdds a fixed launch site where you are standing (ground below you) for the nearest station. Stations with fixed sites only use these.\n\nNearest station: {0} · {1} m from the station office · fixed sites there: {2}",
					["gui.sites.remove"] = "Remove launch site",
					["tip.sites.remove"] = "<b>Remove launch site</b>\nRemoves the nearest fixed launch site within 40 m of you.",
					["gui.volume"] = "Volume",
					["tip.volume"] = "<b>Volume</b>\nVolume of the fireworks sounds. Only for you, also in multiplayer.\n\nNow: {0} %",
					["gui.reset"] = "Reset to default",
					["tip.reset"] = "<b>Reset to default</b>\nResets all values to the mod's defaults. The debug settings are kept.",
					["gui.debug"] = "Debug log",
					["gui.ownlog"] = "Own log file",
					["tip.ownlog"] = "<b>Own log file</b>\nWrites all messages of this mod to its own file instead of Player.log (new file on every game start).\n\nFile: {0}",
					["gui.test"] = "Start test fireworks",
					["gui.teststop"] = "Stop test fireworks",
					["tip.test"] = "<b>Test fireworks</b>\nPlays a whole fireworks night in time-lapse in 4 minutes: single rockets, midnight, big show, fading out, fog. In multiplayer all players see it.",
			},
			["de"] = new()
			{
					["gui.mp.client"] = "Multiplayer: Einstellungen kommen vom Host",
					["gui.mp.client.text"] = "Die Feuerwerks-Einstellungen und der Zeitpunkt kommen vom Host, damit alle dasselbe Feuerwerk sehen. Nur die Lautstärke stellst du selbst ein.",
					["gui.title"] = "Silvesterfeuerwerk",
					["tip.title"] = "<b>Feuerwerk</b>\nIn der echten Silvesternacht und alle paar Spieltage gibt es Feuerwerk über den Städten – weithin sichtbar. Vor Mitternacht nur vereinzelte Raketen, ab Mitternacht das große Spektakel, danach immer weniger bis 3 Uhr. Mit farbigem Licht, Sound und Rauch.\n\nNächstes Silvester: {0} – {1}\nNächste Feuerwerksnacht (Spielzeit): {2}\nRaketen in der Luft: {3} · Sounds: {4}",
					["gui.intensity"] = "Menge des Feuerwerks",
					["tip.intensity"] = "<b>Menge des Feuerwerks</b>\nWie viele Raketen aufsteigen. Am meisten los ist direkt nach Mitternacht.\n\nJetzt: x{0}",
					["gui.before"] = "Beginn vor Mitternacht",
					["tip.before"] = "<b>Beginn vor Mitternacht</b>\nAb so vielen Minuten vor Mitternacht steigen vereinzelt Raketen auf. Das große Spektakel beginnt genau um Mitternacht.\n• 0 min: vor Mitternacht nichts\n\nJetzt: {0} min",
					["gui.after"] = "Ende nach Mitternacht",
					["tip.after"] = "<b>Ende nach Mitternacht</b>\nSo viele Minuten nach Mitternacht dauert das große Spektakel. Danach werden es bis 3 Uhr immer weniger Raketen. Das Feuerwerks-Grundrauschen wird bis {1} min nach Mitternacht leiser.\n\nJetzt: {0} min",
					["gui.radius"] = "Reichweite",
					["tip.radius"] = "<b>Reichweite</b>\nDas Feuerwerk aller Städte bis zu dieser Entfernung von dir wird angezeigt. Bei 15 km siehst du auch das Feuerwerk der Nachbarstadt.\n• Mehr Reichweite = mehr Raketen gleichzeitig (mehr Rechenleistung)\n\nJetzt: {0} km",
					["gui.gamenights"] = "Feuerwerksnächte (Spielzeit)",
					["tip.gamenights"] = "<b>Feuerwerksnächte (Spielzeit)</b>\nZusätzlich zur echten Silvesternacht gibt es alle paar Spieltage eine Feuerwerksnacht an allen Bahnhöfen:\n• Beginn 22 Uhr Spielzeit, Höhepunkt um 0 Uhr, Ende 3 Uhr\n• Die nächste Nacht wird zufällig zwischen Minimum und Maximum Tagen gewählt\n\nNächste Feuerwerksnacht: {0}",
					["gui.daysmin"] = "Feuerwerkstage – Minimum",
					["tip.daysmin"] = "<b>Feuerwerkstage – Minimum</b>\nNeben dem echten Silvester gibt es alle paar Spieltage eine Feuerwerksnacht (gleiche Uhrzeiten, in Spielzeit). Mindestens so viele Spieltage liegen zwischen zwei Feuerwerksnächten; die nächste wird zufällig zwischen Minimum und Maximum gewählt.\n\nJetzt: {0} Tage (zufällig zwischen {0} und {1})\nNächste Feuerwerksnacht: {2}",
					["gui.daysmax"] = "Feuerwerkstage – Maximum",
					["tip.daysmax"] = "<b>Feuerwerkstage – Maximum</b>\nHöchstens so viele Spieltage liegen zwischen zwei Feuerwerksnächten; die nächste wird zufällig zwischen Minimum und Maximum gewählt.\n\nJetzt: {0} Tage (zufällig zwischen {1} und {0})\nNächste Feuerwerksnacht: {2}",
					["tip.gn.in"] = "in {0} Spieltagen",
					["tip.gn.tonight"] = "heute Nacht (Spielzeit)",
					["tip.gn.unknown"] = "unbekannt (Spieluhr nicht verfügbar)",
					["gui.lights"] = "Farbiges Licht",
					["tip.lights"] = "<b>Farbiges Licht</b>\nJede Explosion taucht Landschaft, Züge und Gebäude kurz in ihre Farbe.",
					["gui.smoke"] = "Nebel durch Feuerwerk",
					["tip.smoke"] = "<b>Nebel durch Feuerwerk</b>\nAb Mitternacht macht der Rauch den Nebel immer dichter – am Ende des Hauptteils ist dieser Wert erreicht. Danach baut er sich zusammen mit dem Feuerwerks-Grundrauschen wieder ab.\n• Nur in den Städten mit Feuerwerk (ca. 1 km um den Bahnhof) – vom Berg aus bleibt die Sicht klar\n• Verlässt du die Stadt, baut sich der Nebel gleichmäßig ab\n• 25 %: leichter Dunst · 75 %: dicker Rauch\n\nJetzt: {0} % · aktuell: {1} %",
					["gui.autosites"] = "Automatische Abschussorte",
					["tip.autosites"] = "<b>Automatische Abschussorte</b>\nBahnhöfe ohne feste Abschussorte (sites.json) bekommen automatisch verteilte Orte im Umkreis von 1 km um das Stationsbüro.\n• An: jeder Bahnhof hat Feuerwerk\n• Aus: nur Bahnhöfe mit festen Abschussorten haben Feuerwerk",
					["gui.townsonly"] = "Nur Städte und Orte",
					["tip.townsonly"] = "<b>Nur Städte und Orte</b>\nFeuerwerk nur an Bahnhöfen mit „City“, „Town“ oder „Factory“ im Namen – reine Industriegebiete bleiben dunkel.\n• An: nur Städte und Orte\n• Aus: alle Bahnhöfe\n\nStädte/Orte: {0}",
					["gui.sites.show"] = "Abschussorte anzeigen",
					["tip.sites.show"] = "<b>Abschussorte anzeigen</b>\nZeigt über jedem festen Abschussort eine leuchtend grüne Säule.\n\nFeste Abschussorte: {0} (Datei: {1} im Mod-Ordner)",
					["gui.sites.add"] = "Abschussort hier setzen",
					["tip.sites.add"] = "<b>Abschussort hier setzen</b>\nSetzt einen festen Abschussort dort, wo du stehst (Boden unter dir), für den nächsten Bahnhof. Bahnhöfe mit festen Orten nutzen nur diese.\n\nNächster Bahnhof: {0} · {1} m vom Stationsbüro · feste Orte dort: {2}",
					["gui.sites.remove"] = "Abschussort entfernen",
					["tip.sites.remove"] = "<b>Abschussort entfernen</b>\nEntfernt den nächsten festen Abschussort im Umkreis von 40 m um dich.",
					["gui.volume"] = "Lautstärke",
					["tip.volume"] = "<b>Lautstärke</b>\nLautstärke der Feuerwerks-Sounds. Gilt nur für dich, auch im Multiplayer.\n\nJetzt: {0} %",
					["gui.reset"] = "Auf Standard zurücksetzen",
					["tip.reset"] = "<b>Auf Standard zurücksetzen</b>\nSetzt alle Werte auf die Standardwerte der Mod zurück. Die Debug-Einstellungen bleiben erhalten.",
					["gui.debug"] = "Debug-Log",
					["gui.ownlog"] = "Eigenständiges Mod-Log",
					["tip.ownlog"] = "<b>Eigenständiges Mod-Log</b>\nSchreibt alle Meldungen dieser Mod in eine eigene Datei statt in die Player.log (bei jedem Spielstart neu).\n\nDatei: {0}",
					["gui.test"] = "Testfeuerwerk starten",
					["gui.teststop"] = "Testfeuerwerk stoppen",
					["tip.test"] = "<b>Testfeuerwerk</b>\nSpielt eine ganze Feuerwerksnacht im Zeitraffer in 4 Minuten ab: vereinzelte Raketen, Mitternacht, großes Spektakel, Ausklingen, Nebel. Im Multiplayer sehen es alle Spieler.",
			},
		};

		static Loc()
		{
			LocLanguages.AddTo(langs);
		}

		// Spielsprache → Schlüssel unserer Tabellen
		// Varianten: zh-CN / zh-TW, pt (Portugal) / pt-BR, Norwegisch nb/nn/no → "no"
		private static string ResolveCulture(CultureInfo cc)
		{
			string name = cc.Name ?? "";
			string two = cc.TwoLetterISOLanguageName ?? "en";

			switch (two)
			{
				case "zh":
					return name.Contains("TW") || name.Contains("HK") || name.Contains("MO") || name.Contains("Hant") ? "zh-TW" : "zh-CN";
				case "pt":
					return name.Contains("BR") ? "pt-BR" : "pt";
				case "nb":
				case "nn":
				case "no":
					return "no";
			}

			if (langs.ContainsKey(name))
				return name;

			return two;
		}

		public static void LoadExternal(string modPath)
		{
			try
			{
				string dir = Path.Combine(modPath, "lang");
				if (!Directory.Exists(dir))
					return;

				foreach (string file in Directory.GetFiles(dir, "*.json"))
				{
					string code = Path.GetFileNameWithoutExtension(file);
					string json = File.ReadAllText(file, new UTF8Encoding(false)).TrimStart('\uFEFF');

					if (!langs.TryGetValue(code, out var dict))
					{
						dict = new Dictionary<string, string>();
						langs[code] = dict;
					}

					foreach (var prop in JObject.Parse(json).Properties())
						dict[prop.Name] = prop.Value.ToString();

					Main.Log("Language file loaded: " + code);
				}
			}
			catch (Exception e)
			{
				UnityEngine.Debug.LogWarning("[Fireworks] Could not load language files: " + e.Message);
			}
		}

		// Spielsprache nur einmal pro GUI-Frame ermitteln (I2 ist nicht ganz billig)
		private static int cachedFrame = -1;
		private static string cachedCode = "en";

		public static string CurrentCode
		{
			get
			{
				int frame = UnityEngine.Time.frameCount;
				if (frame == cachedFrame)
					return cachedCode;
				cachedFrame = frame;

				try
				{
					var cc = LocalizationAPI.CC;
					cachedCode = cc != null ? ResolveCulture(cc) : "en";
				}
				catch
				{
					cachedCode = "en";		// I2 noch nicht bereit
				}

				return cachedCode;
			}
		}

		public static string T(string key)
		{
			if (langs.TryGetValue(CurrentCode, out var dict) && dict.TryGetValue(key, out var text))
				return text;

			if (langs["en"].TryGetValue(key, out var en))
				return en;

			return key;
		}

		public static string T(string key, params object[] args)
		{
			try
			{
				return string.Format(T(key), args);
			}
			catch (FormatException)
			{
				return T(key);
			}
		}
	}
}
