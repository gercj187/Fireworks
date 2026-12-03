//FILE:		Shell.cs

using UnityEngine;

namespace Fireworks
{
	// =========================
	// EINE RAKETE (wird wiederverwendet)
	// =========================
	// Ablauf: Aufstieg mit Funkenschweif → Explosion (Partikel + farbiges Licht + Knall) → Ausglühen → zurück in den Pool.
	// Alle Partikelsysteme werden einmal angelegt und pro Rakete nur umkonfiguriert (kein Müll für den GC).
	internal enum BurstType
	{
		Peony,			// Kugel aus farbigen Sternen
		Chrysanthemum,	// Kugel mit Leuchtspuren
		Ring,			// Ring in zufälliger Lage
		Willow,			// goldene Trauerweide, hängt lange nach
		Crackle,		// Goldkugel, danach knisterndes Glitzern
		Palm,			// wenige dicke Goldarme mit Spuren
	}

	internal sealed class Shell
	{
		// --- Objekte ---
		public readonly GameObject Go;
		private readonly ParticleSystem trail, burst, crackle;
		private readonly Light light;

		// --- Zustand ---
		public bool Active { get; private set; }
		private bool exploded;
		private Vector3 pos, vel;
		private float burstHeightY;
		private Vector3 origin, realGround;		// Startpunkt (ggf. verkleinerter Stellvertreter) und echter Startpunkt
		private float scaleK = 1f;
		private Vector3 curveAcc;				// seitliche Beschleunigung (Kurve)
		private float wobbleAmp, wobbleFreq, wobblePhase;				// 1 = echte Größe, < 1 = verkleinerter Stellvertreter für ferne Explosionen
		private float age, burstAge, lightPeak, lightRange;
		private float doneAfter;
		public BurstType Type { get; private set; }
		public Color ColorA { get; private set; }
		public uint Hash { get; private set; }
		public bool HasLight => light.enabled;
		/// <summary>Größe der Explosion 0,25…1.</summary>
		public float BurstScale { get; private set; } = 1f;
		/// <summary>Wo die Explosion wirklich ist (für Sound), auch wenn sie verkleinert näher gezeichnet wird.</summary>
		public Vector3 RealBurstPosition => realGround + (pos - origin) / Mathf.Max(0.0001f, scaleK);

		/// <summary>Wird beim Platzen aufgerufen (Sound, Wolkenleuchten …).</summary>
		public System.Action<Shell, Vector3>? OnBurst;

		public Shell(Transform parent, int index)
		{
			Go = new GameObject("FW_Shell_" + index);
			Go.transform.SetParent(parent, false);

			trail = MakeSystem("Trail", Go.transform);
			burst = MakeSystem("Burst", Go.transform);
			crackle = MakeSystem("Crackle", Go.transform);

			light = Go.AddComponent<Light>();
			light.type = LightType.Point;
			light.shadows = LightShadows.None;
			light.renderMode = LightRenderMode.ForcePixel;
			light.enabled = false;

			SetupTrail();
			Go.SetActive(false);
		}

		private static ParticleSystem MakeSystem(string name, Transform parent)
		{
			var go = new GameObject(name);
			go.transform.SetParent(parent, false);
			var ps = go.AddComponent<ParticleSystem>();
			ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

			var main = ps.main;
			main.playOnAwake = false;
			main.loop = false;
			main.simulationSpace = ParticleSystemSimulationSpace.World;
			main.scalingMode = ParticleSystemScalingMode.Hierarchy;
			main.duration = 1f;

			var em = ps.emission;
			em.rateOverTime = 0f;

			var r = go.GetComponent<ParticleSystemRenderer>();
			r.sharedMaterial = Fx.Additive;
			r.trailMaterial = Fx.Additive;
			r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			r.receiveShadows = false;
			r.maxParticleSize = 0.5f;		// große Sterne in der Nähe nicht bildschirmfüllend
			r.minParticleSize = 0.0012f;	// ganz ferne Sterne nicht unter ~1 Pixel

			Fx.FollowWorldMover(go);
			return ps;
		}

		// Funkenschweif der aufsteigenden Rakete (Funken bleiben in der Luft, Rakete fliegt weiter)
		private void SetupTrail()
		{
			var main = trail.main;
			main.loop = true;
			main.duration = 5f;
			main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.65f);
			main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 3f);
			main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
			main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.75f, 0.35f), new Color(1f, 0.95f, 0.75f));
			main.gravityModifier = 0.3f;
			main.maxParticles = 300;

			var em = trail.emission;
			em.rateOverTime = 0f;
			em.rateOverDistance = 1.2f;

			var shape = trail.shape;
			shape.enabled = true;
			shape.shapeType = ParticleSystemShapeType.Sphere;
			shape.radius = 0.2f;

			var col = trail.colorOverLifetime;
			col.enabled = true;
			col.color = new ParticleSystem.MinMaxGradient(Fade(Color.white, new Color(1f, 0.5f, 0.15f)));

			var size = trail.sizeOverLifetime;
			size.enabled = true;
			size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
		}

		// =========================
		// START
		// =========================
		// origin: Startpunkt der Darstellung (bei k < 1 der verkleinerte Stellvertreter), realGround: echter Startpunkt.
		// Bei k < 1 werden alle Längen, Geschwindigkeiten und die Schwerkraft mit k multipliziert → von der Kamera aus
		// sieht alles genauso aus wie in echter Größe und Entfernung.
		public void Launch(Vector3 origin, float height, BurstType type, Color a, Color b, uint hash, bool withLight, float sizeScale,
			float burstScale, float k, float countScale, Vector3 realGround, float realDist)
		{
			Active = true;
			exploded = false;
			age = 0f;
			burstAge = 0f;
			Type = type;
			ColorA = a;
			Hash = hash;
			BurstScale = burstScale;
			scaleK = k;
			this.origin = origin;
			this.realGround = realGround;
			pos = origin;
			burstHeightY = origin.y + height * k;
			// Flugbahn: ~140 m/s, nicht immer senkrecht – meist leicht schräg (bis ~8°), manche deutlich (bis ~25°)
			float speed = 140f + Rnd(hash, 3) * 20f;
			float tilt = (Rnd(hash, 1) < 0.75f ? Rnd(hash, 30) * 8f : 8f + Rnd(hash, 30) * 17f) * Mathf.Deg2Rad;
			float azim = Rnd(hash, 2) * Mathf.PI * 2f;
			Vector3 side = new Vector3(Mathf.Sin(azim), 0f, Mathf.Cos(azim));
			vel = (Vector3.up * Mathf.Cos(tilt) + side * Mathf.Sin(tilt)) * speed * k;

			// Kurve: seitliche Drift (wie Wind/ungleicher Schub), bei ~30 % der Raketen eine deutliche Kurve
			float az2 = azim + (Rnd(hash, 31) - 0.5f) * Mathf.PI * 1.5f;			// eher in eine andere Richtung als die Neigung
			float curveStrength = Rnd(hash, 32) < 0.3f ? 12f + Rnd(hash, 33) * 22f : Rnd(hash, 33) * 6f;		// m/s²
			curveAcc = new Vector3(Mathf.Sin(az2), 0f, Mathf.Cos(az2)) * curveStrength * k;

			// Trudeln: ~20 % der Raketen schlingern leicht
			wobbleAmp = Rnd(hash, 34) < 0.2f ? (6f + Rnd(hash, 35) * 10f) * k : 0f;		// m/s
			wobbleFreq = 2.5f + Rnd(hash, 36) * 3f;											// Hz
			wobblePhase = Rnd(hash, 37) * 6.283f;

			ConfigureTrail(k, sizeScale);
			Go.SetActive(true);
			Go.transform.position = pos;
			trail.transform.position = pos;
			trail.Clear(true);
			trail.Play(true);

			ConfigureBurst(type, a, b, hash, sizeScale, burstScale, k, countScale);
			light.enabled = false;
			lightPeak = withLight ? (5f + Rnd(hash, 4) * 3f) * Mathf.Lerp(0.6f, 1f, burstScale) : 0f;
			lightRange = (type == BurstType.Willow || type == BurstType.Palm ? 420f : 340f) * Mathf.Lerp(0.55f, 1f, burstScale);
			light.color = Color.Lerp(a, Color.white, 0.15f);
		}

		private void ConfigureTrail(float k, float sizeScale)
		{
			var main = trail.main;
			main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f * k, 3f * k);
			float s = k * Mathf.Min(sizeScale, 2f);
			main.startSize = new ParticleSystem.MinMaxCurve(0.8f * s, 1.6f * s);
			main.gravityModifier = 0.3f * k;
			var em = trail.emission;
			em.rateOverDistance = Mathf.Min(1.2f / Mathf.Max(0.01f, k), 10f);
			var shape = trail.shape;
			shape.radius = 0.2f * k;
		}

		/// <summary>Weiterrechnen; false = fertig (zurück in den Pool).</summary>
		public bool Tick(float dt)
		{
			if (!Active)
				return false;
			age += dt;

			if (!exploded)
			{
				vel += Physics.gravity * (dt * 0.35f * scaleK);		// Rakete wird etwas langsamer
				vel += curveAcc * dt;									// seitliche Kurve
				Vector3 step = vel * dt;
				if (wobbleAmp > 0f)
				{
					// Schlingern quer zur Flugrichtung (nur Position, Geschwindigkeit bleibt)
					float w = Mathf.Sin(age * wobbleFreq * 6.283f + wobblePhase) * wobbleAmp * dt;
					float w2 = Mathf.Cos(age * wobbleFreq * 4.1f + wobblePhase) * wobbleAmp * 0.6f * dt;
					step += new Vector3(w, 0f, w2);
				}
				pos += step;
				trail.transform.position = pos;
				if (pos.y >= burstHeightY || vel.y < 8f * scaleK || age > 4f)
					Explode();
				return true;
			}

			burstAge += dt;
			if (light.enabled)
			{
				// greller Blitz, dann schnell abklingend
				float k = burstAge < 0.08f ? burstAge / 0.08f : Mathf.Exp(-(burstAge - 0.08f) * 2.6f);
				light.intensity = lightPeak * k;
				if (k < 0.02f)
					light.enabled = false;
			}

			if (burstAge > doneAfter && burst.particleCount == 0 && crackle.particleCount == 0 && trail.particleCount == 0)
			{
				Stop();
				return false;
			}
			return true;
		}

		private void Explode()
		{
			exploded = true;
			trail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
			Go.transform.position = pos;
			burst.transform.position = pos;
			crackle.transform.position = pos;
			burst.Play(true);
			if (Type == BurstType.Crackle)
				crackle.Play(true);
			if (lightPeak > 0f)
			{
				light.range = lightRange;
				light.intensity = 0f;
				light.enabled = true;
			}
			OnBurst?.Invoke(this, pos);
		}

		public void Stop()
		{
			Active = false;
			light.enabled = false;
			trail.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
			burst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
			crackle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
			Go.SetActive(false);
		}

		// =========================
		// EXPLOSIONSARTEN
		// =========================
		// sizeScale: weit entfernte Feuerwerke etwas größere Sterne, damit sie nicht zu Pixeln schrumpfen
		// burstScale: Größe der Explosion 0,25…1 (Radius über die Sterngeschwindigkeit), k: Stellvertreter-Maßstab,
		// countScale: weniger Sterne in großer Entfernung
		private void ConfigureBurst(BurstType type, Color a, Color b, uint hash, float sizeScale, float burstScale, float k, float countScale)
		{
			var main = burst.main;
			var em = burst.emission;
			var shape = burst.shape;
			var lvol = burst.limitVelocityOverLifetime;
			var col = burst.colorOverLifetime;
			var size = burst.sizeOverLifetime;
			var trails = burst.trails;
			var r = burst.GetComponent<ParticleSystemRenderer>();

			int count;
			float speed, life, grav, drag, sz;
			bool useTrails = false, stretched = false;
			Color end = a * 0.6f;

			switch (type)
			{
				case BurstType.Chrysanthemum:
					count = 120; speed = 62f; life = 2.6f; grav = 0.30f; drag = 0.9f; sz = 4.5f; useTrails = true;
					break;
				case BurstType.Ring:
					count = 90; speed = 58f; life = 2.3f; grav = 0.22f; drag = 0.9f; sz = 5f;
					break;
				case BurstType.Willow:
					count = 110; speed = 48f; life = 4.8f; grav = 0.55f; drag = 1.1f; sz = 3.5f; useTrails = true; stretched = true;
					a = new Color(1f, 0.78f, 0.38f); b = new Color(1f, 0.6f, 0.22f); end = new Color(0.9f, 0.35f, 0.08f);
					break;
				case BurstType.Crackle:
					count = 90; speed = 50f; life = 1.8f; grav = 0.35f; drag = 1.0f; sz = 4f;
					a = new Color(1f, 0.85f, 0.55f); b = Color.white; end = new Color(1f, 0.6f, 0.2f);
					break;
				case BurstType.Palm:
					count = 14; speed = 55f; life = 3.6f; grav = 0.6f; drag = 0.7f; sz = 8f; useTrails = true; stretched = true;
					a = new Color(1f, 0.8f, 0.4f); b = new Color(1f, 0.9f, 0.6f); end = new Color(1f, 0.45f, 0.1f);
					break;
				default:		// Peony
					count = 150; speed = 60f; life = 2.4f; grav = 0.28f; drag = 0.95f; sz = 5f;
					break;
			}

			// Größe: Radius ∝ Geschwindigkeit (linearer Luftwiderstand) → Geschwindigkeit mal burstScale.
			// Kleine Explosionen haben auch etwas kleinere und weniger Sterne.
			int minCount = type == BurstType.Palm ? 8 : 24;
			count = Mathf.Max(minCount, Mathf.RoundToInt(count * Mathf.Lerp(0.5f, 1f, burstScale) * countScale));
			speed *= burstScale * k;
			sz *= sizeScale * Mathf.Lerp(0.55f, 1f, burstScale) * k;
			grav *= k;
			main.duration = 1f;
			main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.8f, life * 1.1f);
			main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.85f, speed * 1.05f);
			main.startSize = new ParticleSystem.MinMaxCurve(sz * 0.8f, sz * 1.2f);
			main.startColor = new ParticleSystem.MinMaxGradient(a, b);
			main.gravityModifier = grav;
			main.maxParticles = count + 20;

			em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

			shape.enabled = true;
			if (type == BurstType.Ring)
			{
				shape.shapeType = ParticleSystemShapeType.Circle;
				shape.radius = 0.5f;
				shape.radiusThickness = 0f;		// nur vom Rand → sauberer Ring
				shape.arc = 360f;
				shape.rotation = new Vector3(Rnd(hash, 20) * 180f, Rnd(hash, 21) * 360f, 0f);
			}
			else
			{
				shape.shapeType = ParticleSystemShapeType.Sphere;
				shape.radius = 0.5f;
				shape.radiusThickness = 0f;		// gleichmäßige Kugel
				shape.rotation = Vector3.zero;
			}

			lvol.enabled = true;
			lvol.limit = 1000f;					// keine harte Grenze, nur Luftwiderstand
			lvol.drag = drag;
			lvol.multiplyDragByParticleSize = false;
			lvol.multiplyDragByParticleVelocity = false;		// linearer Luftwiderstand (quadratisch bremst sofort ab)

			col.enabled = true;
			col.color = new ParticleSystem.MinMaxGradient(Fade(Color.white, end));

			size.enabled = true;
			size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.35f));

			trails.enabled = useTrails;
			if (useTrails)
			{
				trails.mode = ParticleSystemTrailMode.PerParticle;
				trails.ratio = type == BurstType.Palm ? 1f : 0.6f;
				trails.lifetime = new ParticleSystem.MinMaxCurve(type == BurstType.Willow ? 0.45f : 0.25f);
				trails.minVertexDistance = 2f * k;
				trails.dieWithParticles = true;
				trails.inheritParticleColor = true;
				trails.widthOverTrail = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
				trails.colorOverTrail = new ParticleSystem.MinMaxGradient(Fade(Color.white, Color.white));
			}

			r.renderMode = stretched ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
			r.velocityScale = stretched ? 0.04f : 0f;
			r.lengthScale = stretched ? 1.5f : 1f;

			doneAfter = life * 1.2f + 0.5f;

			// Knistern: nach ~1 s viele winzige, kurz aufblitzende Funken im Bereich der Kugel
			if (type == BurstType.Crackle)
			{
				var cm = crackle.main;
				cm.startDelay = new ParticleSystem.MinMaxCurve(0.7f, 1.3f);
				cm.startLifetime = new ParticleSystem.MinMaxCurve(0.08f, 0.25f);
				float cs1 = sizeScale * Mathf.Lerp(0.6f, 1f, burstScale) * k;
				cm.startSpeed = new ParticleSystem.MinMaxCurve(0f, 2f * k);
				cm.startSize = new ParticleSystem.MinMaxCurve(1.5f * cs1, 3f * cs1);
				cm.startColor = new ParticleSystem.MinMaxGradient(Color.white, new Color(1f, 0.9f, 0.6f));
				cm.gravityModifier = 0.1f * k;
				cm.maxParticles = 400;
				var cem = crackle.emission;
				short c1 = (short)Mathf.Max(15, Mathf.RoundToInt(80f * Mathf.Lerp(0.35f, 1f, burstScale) * countScale));
				short c2 = (short)Mathf.Max(10, Mathf.RoundToInt(60f * Mathf.Lerp(0.35f, 1f, burstScale) * countScale));
				cem.SetBursts(new[]
				{
					new ParticleSystem.Burst(0f, c1), new ParticleSystem.Burst(0.15f, c1),
					new ParticleSystem.Burst(0.3f, c1), new ParticleSystem.Burst(0.45f, c2)
				});
				var cs = crackle.shape;
				cs.enabled = true;
				cs.shapeType = ParticleSystemShapeType.Sphere;
				cs.radius = 38f * burstScale * k;
				cs.radiusThickness = 1f;
				doneAfter = Mathf.Max(doneAfter, 2.5f);
			}
		}

		// Farbe hell → Endfarbe, Alpha 1 → 0 (erst spät ausblenden)
		private static Gradient Fade(Color start, Color end)
		{
			var g = new Gradient();
			g.SetKeys(
				new[] { new GradientColorKey(start, 0f), new GradientColorKey(Color.Lerp(start, end, 0.6f), 0.4f), new GradientColorKey(end, 1f) },
				new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.55f), new GradientAlphaKey(0f, 1f) });
			return g;
		}

		public static float Rnd(uint hash, uint salt) => (Hash32(hash, salt) & 0xFFFFFF) / 16777216f;

		public static uint Hash32(uint a, uint b)
		{
			unchecked
			{
				uint h = a * 0x9E3779B1u ^ (b + 0x7F4A7C15u) * 0x85EBCA77u;
				h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
				return h;
			}
		}
	}
}
