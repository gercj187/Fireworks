//FILE:		Fx.cs

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;

namespace Fireworks
{
	// =========================
	// GEMEINSAME RESSOURCEN
	// =========================
	// Material für leuchtende (additive) Partikel, weiche Punkt-Textur, Sounds aus Sounds/*.wav, Audio-Mischpult-Gruppe
	// des Spiels und der Helfer für die Ursprungs-Verschiebung von DV (WorldMover).
	// Unity kann zur Laufzeit keine Shader übersetzen → wir nehmen einen Partikel-Shader, den das Spiel mitbringt.
	internal static class Fx
	{
		public static Material Additive = null!;
		public static bool Ready { get; private set; }

		private static readonly Dictionary<string, List<AudioClip>> sounds = new Dictionary<string, List<AudioClip>>();
		private static string soundFolder = "";
		public static AudioMixerGroup? MixerGroup;
		private static bool mixerSearched;

		// =========================
		// MATERIAL
		// =========================
		public static void EnsureMaterial()
		{
			if (Ready)
				return;

			var tex = MakeDotTexture(64);
			Shader? shader = null;
			string how = "";
			foreach (var name in new[] { "Legacy Shaders/Particles/Additive", "Particles/Additive", "Mobile/Particles/Additive" })
			{
				shader = Shader.Find(name);
				if (shader != null) { how = name; break; }
			}

			if (shader != null)
			{
				Additive = new Material(shader) { name = "Fireworks.Additive", mainTexture = tex };
				if (Additive.HasProperty("_TintColor"))
					Additive.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));		// Legacy-Shader verdoppeln → neutral
			}
			else if ((shader = Shader.Find("Particles/Standard Unlit")) != null)
			{
				// Standard-Partikelshader auf "Additiv" stellen (wie es Unitys Inspector macht)
				Additive = new Material(shader) { name = "Fireworks.Additive", mainTexture = tex };
				Additive.SetFloat("_Mode", 4f);
				Additive.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
				Additive.SetInt("_DstBlend", (int)BlendMode.One);
				Additive.SetInt("_ZWrite", 0);
				Additive.DisableKeyword("_ALPHATEST_ON");
				Additive.EnableKeyword("_ALPHABLEND_ON");
				Additive.DisableKeyword("_ALPHAPREMULTIPLY_ON");
				Additive.DisableKeyword("_ALPHAMODULATE_ON");
				Additive.SetOverrideTag("RenderType", "Transparent");
				Additive.renderQueue = (int)RenderQueue.Transparent;
				how = "Particles/Standard Unlit (additive)";
			}
			else
			{
				// ein additives Partikelmaterial aus dem Spiel übernehmen (Funken, Lampen …)
				var found = Resources.FindObjectsOfTypeAll<Material>()
					.FirstOrDefault(m => m != null && m.shader != null && m.shader.name.IndexOf("Particle", StringComparison.OrdinalIgnoreCase) >= 0
						&& m.shader.name.IndexOf("Add", StringComparison.OrdinalIgnoreCase) >= 0);
				if (found != null)
				{
					Additive = new Material(found) { name = "Fireworks.Additive", mainTexture = tex };
					how = "game material " + found.name + " (" + found.shader.name + ")";
				}
				else
				{
					Additive = new Material(Shader.Find("Sprites/Default")) { name = "Fireworks.Additive", mainTexture = tex };
					how = "Sprites/Default (fallback, not additive)";
				}
			}
			Main.Info("Particle material: " + how);
			Ready = true;
		}

		// weicher, heller Punkt: Farbe UND Alpha fallen zum Rand ab (funktioniert additiv wie mit Alpha)
		private static Texture2D MakeDotTexture(int size)
		{
			var t = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
			{
				name = "Fireworks.Dot",
				wrapMode = TextureWrapMode.Clamp,
				filterMode = FilterMode.Bilinear,
				hideFlags = HideFlags.DontUnloadUnusedAsset
			};
			var px = new Color32[size * size];
			float c = (size - 1) * 0.5f;
			for (int y = 0; y < size; y++)
				for (int x = 0; x < size; x++)
				{
					float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;		// 0 Mitte … 1 Rand
					float core = Mathf.Clamp01(1f - d * 2.2f);
					float glow = Mathf.Pow(Mathf.Clamp01(1f - d), 2.2f);
					float v = Mathf.Clamp01(core * 0.7f + glow * 0.6f);
					byte b = (byte)(v * 255f);
					px[y * size + x] = new Color32(b, b, b, b);
				}
			t.SetPixels32(px);
			t.Apply(true, true);
			return t;
		}

		// =========================
		// SOUNDS (Sounds/<art>_<nr>.wav, PCM 16 bit)
		// =========================
		public static void LoadSounds(string modPath)
		{
			soundFolder = Path.Combine(modPath, "Sounds");
			sounds.Clear();
			if (!Directory.Exists(soundFolder))
			{
				Main.Warn("Folder missing: " + soundFolder);
				return;
			}
			int n = 0;
			foreach (var file in Directory.GetFiles(soundFolder, "*.wav").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
			{
				var clip = LoadWav(file);
				if (clip == null)
					continue;
				string kind = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
				int us = kind.IndexOf('_');
				if (us > 0) kind = kind.Substring(0, us);
				if (!sounds.TryGetValue(kind, out var list))
					sounds[kind] = list = new List<AudioClip>();
				list.Add(clip);
				n++;
			}
			Main.Info($"Sounds loaded: {n} ({string.Join(", ", sounds.Select(kv => kv.Key + " " + kv.Value.Count))})");
		}

		/// <summary>Gibt es Sounds dieser Art?</summary>
		public static bool Has(string kind) => sounds.TryGetValue(kind, out var list) && list.Count > 0;

		/// <summary>Ein Sound der Art (launch, whistle, boom, boomfar, crackle, ambient) – Auswahl über den Hash (im MP überall gleich).</summary>
		public static AudioClip? Sound(string kind, uint hash)
		{
			if (!sounds.TryGetValue(kind, out var list) || list.Count == 0)
				return null;
			return list[(int)(hash % (uint)list.Count)];
		}

		public static int SoundCount => sounds.Values.Sum(l => l.Count);

		private static AudioClip? LoadWav(string path)
		{
			try
			{
				byte[] b = File.ReadAllBytes(path);
				if (b.Length < 44 || b[0] != 'R' || b[1] != 'I' || b[2] != 'F' || b[3] != 'F')
					return null;
				int channels = 1, rate = 44100, bits = 16, dataOff = -1, dataLen = 0;
				int pos = 12;
				while (pos + 8 <= b.Length)
				{
					string id = System.Text.Encoding.ASCII.GetString(b, pos, 4);
					int len = BitConverter.ToInt32(b, pos + 4);
					if (id == "fmt ")
					{
						channels = BitConverter.ToInt16(b, pos + 10);
						rate = BitConverter.ToInt32(b, pos + 12);
						bits = BitConverter.ToInt16(b, pos + 22);
					}
					else if (id == "data")
					{
						dataOff = pos + 8;
						dataLen = Math.Min(len, b.Length - dataOff);
						break;
					}
					pos += 8 + len + (len & 1);
				}
				if (dataOff < 0 || bits != 16 || channels < 1)
				{
					Main.Warn($"Sound {Path.GetFileName(path)}: only PCM 16 bit WAV is supported");
					return null;
				}
				int samples = dataLen / 2;
				var data = new float[samples];
				for (int i = 0; i < samples; i++)
					data[i] = BitConverter.ToInt16(b, dataOff + i * 2) / 32768f;
				var clip = AudioClip.Create("FW_" + Path.GetFileNameWithoutExtension(path), samples / channels, channels, rate, false);
				clip.SetData(data, 0);
				clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
				return clip;
			}
			catch (Exception e)
			{
				Main.Warn($"Sound {Path.GetFileName(path)} could not be loaded: {e.Message}");
				return null;
			}
		}

		/// <summary>true, wenn die Ausgabe über die Rad/Schiene-Gruppe des Spiels läuft (das Spiel dämpft sie im Führerstand).</summary>
		public static bool GameMuffles { get; private set; }

		private static float nextMixerTry;

		/// <summary>
		/// Mischpult-Gruppe des Spiels: bevorzugt AudioManager.railWheelGroup – die dämpft das Spiel selbst, wenn man in
		/// einer geschlossenen Lok sitzt (so auch die Drehscheibenglocke in PhysxSimulationRework). Per Reflection, und
		/// solange der AudioManager noch nicht da ist, höchstens alle 2 s neu versucht. Ersatz: eine Umgebungs-Gruppe.
		/// </summary>
		public static void FindMixerGroup()
		{
			if (GameMuffles || Time.unscaledTime < nextMixerTry)
				return;
			nextMixerTry = Time.unscaledTime + 2f;
			try
			{
				var g = RailWheelGroup();
				if (g != null)
				{
					MixerGroup = g;
					GameMuffles = true;
					Main.Info("Audio output: AudioManager.railWheelGroup (" + g.name + ") – muffled in cabs by the game");
					return;
				}
				if (mixerSearched)
					return;
				mixerSearched = true;
				var groups = Resources.FindObjectsOfTypeAll<AudioSource>()
					.Where(a => a != null && a.outputAudioMixerGroup != null)
					.Select(a => a.outputAudioMixerGroup)
					.Distinct()
					.ToList();
				Main.Log("Audio mixer groups: " + string.Join(", ", groups.Select(x => x.name)));
				foreach (var key in new[] { "World", "Ambien", "Environment", "Effects", "SFX", "Sfx" })
				{
					var f = groups.FirstOrDefault(x => x.name.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0);
					if (f != null)
					{
						MixerGroup = f;
						break;
					}
				}
				Main.Info("Audio output (railWheelGroup not found yet): " + (MixerGroup != null ? MixerGroup.name : "default"));
			}
			catch (Exception e)
			{
				Main.Log("Mixer search failed: " + e.Message);
			}
		}

		private static Type? audioManagerType;
		private static System.Reflection.FieldInfo? railWheelField;

		private static AudioMixerGroup? RailWheelGroup()
		{
			if (audioManagerType == null)
			{
				var asm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "Assembly-CSharp");
				if (asm == null)
					return null;
				Type[] types;
				try { types = asm.GetTypes(); }
				catch (System.Reflection.ReflectionTypeLoadException e) { types = e.Types.Where(x => x != null).ToArray(); }
				audioManagerType = types.FirstOrDefault(x => x.Name == "AudioManager" && typeof(UnityEngine.Object).IsAssignableFrom(x));
				if (audioManagerType == null)
					return null;
				railWheelField = audioManagerType.GetField("railWheelGroup",
					System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
			}
			if (railWheelField == null)
				return null;
			var am = UnityEngine.Object.FindObjectOfType(audioManagerType);
			return am != null ? railWheelField.GetValue(am) as AudioMixerGroup : null;
		}

		// =========================
		// URSPRUNGS-VERSCHIEBUNG (DV verschiebt die Welt, wenn man weit fährt)
		// =========================
		private static Type? worldMoverSpaceType;
		private static bool worldMoverSearched;

		private static void SearchWorldMover()
		{
			if (worldMoverSearched)
				return;
			worldMoverSearched = true;
			try
			{
				var asm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "Assembly-CSharp");
				if (asm == null)
					return;
				Type[] types;
				try { types = asm.GetTypes(); }
				catch (System.Reflection.ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray()!; }
				worldMoverSpaceType = types.FirstOrDefault(t => t.Name == "WorldMoverParticleSimulationSpace");
				Main.Log($"WorldMover particle space: {(worldMoverSpaceType != null ? "ok" : "not found")}");
			}
			catch { }
		}

		/// <summary>Partikel im Weltraum mit der Ursprungs-Verschiebung mitziehen (wie der Regen des Spiels).</summary>
		public static void FollowWorldMover(GameObject go)
		{
			SearchWorldMover();
			if (worldMoverSpaceType != null && go.GetComponent(worldMoverSpaceType) == null)
			{
				try { go.AddComponent(worldMoverSpaceType); }
				catch { }
			}
		}
	}
}
