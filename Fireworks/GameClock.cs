//FILE:		GameClock.cs

using System;
using System.Linq;
using System.Reflection;

namespace Fireworks
{
	// =========================
	// SPIELUHR (Datum und Uhrzeit im Spiel)
	// =========================
	// Derail Valley nutzt für Tag/Nacht das "Time of Day"-Paket (TOD_Sky). Gelesen wird per Reflection, damit die Mod
	// auch dann lädt, wenn sich der Typ einmal ändert: TOD_Sky.Instance.Cycle.DateTime (Ersatz: Year/Month/Day/Hour).
	// Ist nichts zu finden, gibt es keine Feuerwerksnächte nach Spielzeit (Silvester nach echter Uhr geht weiter) und
	// das Log nennt die gefundenen Kandidaten.
	internal static class GameClock
	{
		private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
		private const BindingFlags Stat = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

		private static Type? skyType;
		private static MemberInfo? instanceMember, cycleMember, dateTimeMember, yearM, monthM, dayM, hourM;
		private static bool searched;
		private static UnityEngine.Object? cachedSky;
		private static float nextFind;

		public static bool Available { get; private set; }

		/// <summary>Spiel-Datum und -Uhrzeit; false, wenn die Spieluhr (noch) nicht lesbar ist.</summary>
		public static bool TryGet(out DateTime dt)
		{
			dt = default;
			try
			{
				Search();
				if (skyType == null || cycleMember == null)
					return false;

				object? sky = GetSky();
				if (sky == null)
					return false;
				object? cycle = Get(cycleMember, sky);
				if (cycle == null)
					return false;

				if (dateTimeMember != null && Get(dateTimeMember, cycle) is DateTime d && d.Year > 1)
				{
					dt = d;
					return true;
				}
				if (yearM != null && monthM != null && dayM != null && hourM != null)
				{
					int y = Convert.ToInt32(Get(yearM, cycle));
					int m = Convert.ToInt32(Get(monthM, cycle));
					int day = Convert.ToInt32(Get(dayM, cycle));
					double h = Convert.ToDouble(Get(hourM, cycle));
					dt = new DateTime(Math.Max(1, y), Math.Min(12, Math.Max(1, m)), 1).AddDays(Math.Max(0, day - 1)).AddHours(h);
					return true;
				}
			}
			catch (Exception e)
			{
				Main.Log("Game clock: " + e.Message);
			}
			return false;
		}

		/// <summary>Laufende Tagesnummer des Spieldatums (für "alle x Tage").</summary>
		public static int DayNumber(DateTime dt) => (int)(dt.Date.Ticks / TimeSpan.TicksPerDay);

		private static object? GetSky()
		{
			if (instanceMember != null)
			{
				var v = Get(instanceMember, null);
				if (v != null)
					return v;
			}
			// kein statisches Instance → Objekt in der Szene suchen (höchstens einmal pro Sekunde)
			if (cachedSky != null)
				return cachedSky;
			if (UnityEngine.Time.unscaledTime < nextFind)
				return null;
			nextFind = UnityEngine.Time.unscaledTime + 1f;
			cachedSky = UnityEngine.Object.FindObjectOfType(skyType!);
			return cachedSky;
		}

		private static void Search()
		{
			if (searched)
				return;
			searched = true;

			foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
			{
				try
				{
					skyType = asm.GetType("TOD_Sky", false);
					if (skyType != null)
						break;
				}
				catch { }
			}

			if (skyType == null)
			{
				Main.Warn("Game clock: TOD_Sky not found – fireworks nights by game time are off. Candidates: " + Candidates());
				return;
			}

			instanceMember = (MemberInfo?)skyType.GetProperty("Instance", Stat) ?? skyType.GetField("Instance", Stat);
			cycleMember = (MemberInfo?)skyType.GetProperty("Cycle", Inst) ?? skyType.GetField("Cycle", Inst);
			Type? cycleType = MemberType(cycleMember);
			if (cycleType != null)
			{
				dateTimeMember = Find(cycleType, "DateTime");
				yearM = Find(cycleType, "Year");
				monthM = Find(cycleType, "Month");
				dayM = Find(cycleType, "Day");
				hourM = Find(cycleType, "Hour");
			}
			Available = cycleMember != null && (dateTimeMember != null || hourM != null);
			Main.Info($"Game clock: TOD_Sky ({skyType.Assembly.GetName().Name}), Instance {(instanceMember != null ? "yes" : "no")}, " +
				$"Cycle {(cycleMember != null ? "yes" : "no")}, DateTime {(dateTimeMember != null ? "yes" : "no")} → {(Available ? "ok" : "NOT usable")}");
		}

		private static MemberInfo? Find(Type t, string name) => (MemberInfo?)t.GetProperty(name, Inst) ?? t.GetField(name, Inst);

		private static Type? MemberType(MemberInfo? m) => m is PropertyInfo p ? p.PropertyType : m is FieldInfo f ? f.FieldType : null;

		private static object? Get(MemberInfo m, object? target) => m is PropertyInfo p ? p.GetValue(target, null) : m is FieldInfo f ? f.GetValue(target) : null;

		private static Type[] SafeTypes(Assembly a)
		{
			try { return a.GetTypes(); }
			catch (ReflectionTypeLoadException e) { return e.Types.Where(x => x != null).ToArray(); }
			catch { return new Type[0]; }
		}

		// fürs Log: Typen, die nach Spieluhr aussehen
		private static string Candidates()
		{
			try
			{
				var names = AppDomain.CurrentDomain.GetAssemblies()
					.Where(a => a.GetName().Name.StartsWith("Assembly-CSharp") || a.GetName().Name.StartsWith("DV"))
					.SelectMany(SafeTypes)
					.Where(t => t != null && (t.Name.IndexOf("TimeOfDay", StringComparison.OrdinalIgnoreCase) >= 0
						|| t.Name.IndexOf("WorldTime", StringComparison.OrdinalIgnoreCase) >= 0
						|| t.Name.IndexOf("GameTime", StringComparison.OrdinalIgnoreCase) >= 0
						|| t.Name.StartsWith("TOD_")))
					.Select(t => t.FullName)
					.Take(25);
				return string.Join(", ", names);
			}
			catch (Exception e)
			{
				return e.Message;
			}
		}
	}
}
