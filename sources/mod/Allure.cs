using System;
using Microsoft.Xna.Framework;

namespace Foueville
{
	// La façon de bouger d'un joueur, calculée en continu : marche, course, saut, chute, réception, accroupi, coup d'arme, repos.
	// Mesures du modèle : 44 de haut, hanches à 11, cou à 26, épaules à 25. L'avant est vers +Z, le bras droit en +X.
	public class Allure
	{
		public float Accroupi, Phase, Pas, Avant, Cote, Course, Air, Chute, Vire, Temps, Graine;
		public float Coup = -1f, Recul; // 0 à 1 : où en est le coup d'arme ; recul d'un tir
		private float _choc, _vChoc, _vy, _angle;
		private bool _enAir, _connu;
		public bool Libre = true;

		private static float Vers(float a, float b, float vite, float dt) => a + (b - a) * (1f - MathF.Exp(-vite * dt));

		// vitesse en blocs par seconde, face : direction regardée (horizontale)
		public void Avancer(float dt, Vector3 vitesse, Vector3 face, bool enAir, float accroupi)
		{
			dt = Math.Clamp(dt, 0f, 0.1f);
			Temps += dt;
			Accroupi = Vers(Accroupi, accroupi, 14f, dt);
			var f = new Vector2(face.X, face.Z);
			f = f.LengthSquared() > 1e-6f ? Vector2.Normalize(f) : Vector2.UnitY;
			float av = vitesse.X * f.X + vitesse.Z * f.Y, co = vitesse.X * f.Y - vitesse.Z * f.X, v = MathF.Sqrt(av * av + co * co);
			Pas = Vers(Pas, Math.Clamp(v / 5f, 0f, 1f) * (enAir ? 0.25f : 1f), 11f, dt);
			Course = Vers(Course, Math.Clamp((v - 7f) / 6f, 0f, 1f), 7f, dt);
			Avant = Vers(Avant, v > 0.3f ? av / v : 0f, 11f, dt);
			Cote = Vers(Cote, v > 0.3f ? co / v : 0f, 11f, dt);
			Phase += Math.Min(v, 11f) * 1.72f * dt * (av < -0.3f * v ? -1f : 1f);
			if (Phase > MathF.Tau) Phase -= MathF.Tau;
			if (Phase < 0f) Phase += MathF.Tau;
			Air = Vers(Air, enAir ? 1f : 0f, enAir ? 12f : 18f, dt);
			Chute = Vers(Chute, enAir ? Math.Clamp(-vitesse.Y / 14f, -0.6f, 1f) : 0f, 8f, dt);
			float a = MathF.Atan2(f.X, f.Y), tourne = _connu ? MathHelper.WrapAngle(a - _angle) / Math.Max(dt, 0.004f) : 0f;
			(_angle, _connu) = (a, true);
			Vire = Vers(Vire, Math.Clamp(tourne * 0.05f, -1f, 1f), 9f, dt);
			// Réception : un ressort, d'autant plus tassé que la chute était rapide.
			if (_enAir && !enAir && _vy < -5f) _vChoc += Math.Min(1f, (-_vy - 5f) / 16f) * 9f;
			if (enAir) _vy = vitesse.Y;
			_enAir = enAir;
			_vChoc += (-170f * _choc - 19f * _vChoc) * dt;
			_choc = Math.Clamp(_choc + _vChoc * dt, -0.15f, 0.8f);
		}

		private static float Doux(float x) { x = Math.Clamp(x, 0f, 1f); return x * x * (3f - 2f * x); }

		// Élan, frappe rapide, puis retour : -1 armé en arrière, +1 passé devant.
		private float Torsade => Coup < 0f ? 0f : Coup < 0.28f ? -0.55f * Doux(Coup / 0.28f) : Coup < 0.62f ? MathHelper.Lerp(-0.55f, 1f, Doux((Coup - 0.28f) / 0.34f)) : 1f - Doux((Coup - 0.62f) / 0.38f);
		private float Elan => Coup < 0f ? 0f : MathF.Sin(MathF.PI * Math.Clamp(Coup, 0f, 1f));

		// Angle du bras qui frappe, en continu, à partir des trois positions du jeu (en haut derrière, en haut devant, devant).
		public static float BrasDuCoup(float c, float a1, float a2, float a3)
		{
			if (c < 0.24f) return a1 + 0.3f * Doux(c / 0.24f);
			if (c < 0.66f) { float k = Doux((c - 0.24f) / 0.42f); return MathHelper.Lerp(MathHelper.Lerp(a1 + 0.3f, a2, k), MathHelper.Lerp(a2, a3 - 0.35f, k), k); }
			return MathHelper.Lerp(a3 - 0.35f, a3, Doux((c - 0.66f) / 0.34f));
		}

		private const float Penche = 0.45f, Descend = 2.5f, Recule = 3f;
		private static readonly Vector3 Hanches = new(0f, 11f, 0f), Cou = new(0f, 26f, 0f);

		private float AngleJambe(float s) => 0.78f * Pas * (1f + 0.18f * Course) * (1f - 0.35f * Accroupi) * MathF.Sin(Phase) * s;
		private float Tasse => 11f * (1f - MathF.Cos(AngleJambe(1f))) * 0.85f + Math.Max(0f, _choc) * 4.5f - 0.35f * Pas * MathF.Abs(MathF.Cos(Phase));
		private float Plie => Math.Clamp(Accroupi + Math.Max(0f, _choc) * 0.5f, 0f, 1f);

		public Matrix Haut
		{
			get
			{
				float repos = 1f - Pas, lent = MathF.Sin(Temps * 1.9f + Graine);
				float penche = Penche * Plie + (0.05f * Pas + 0.17f * Course) * Avant + 0.06f * Math.Max(0f, Chute) + 0.14f * Elan - 0.07f * Recul + 0.008f * lent * repos;
				float tourne = 0.13f * Pas * MathF.Sin(Phase) * (1f - Plie * 0.5f) - 0.42f * Torsade;
				float roule = 0.07f * Cote * Pas + 0.05f * Vire * Pas + 0.03f * Pas * MathF.Cos(Phase);
				return Matrix.CreateTranslation(-Hanches) * Matrix.CreateRotationY(tourne) * Matrix.CreateRotationZ(-roule) * Matrix.CreateRotationX(penche)
					* Matrix.CreateTranslation(Hanches + new Vector3(0f, -Descend * Plie - Tasse + 0.18f * lent * repos, -Recule * Plie - 1.2f * Recul));
			}
		}

		public Matrix Tete
		{
			get
			{
				Vector3 d = Vector3.Transform(Cou, Haut) - Cou;
				float calme = (1f - Pas) * (1f - Air);
				return Matrix.CreateTranslation(-Cou) * Matrix.CreateRotationZ(-0.05f * Vire) * Matrix.CreateRotationX(0.02f * MathF.Sin(Temps * 1.9f + Graine - 0.6f) * calme) * Matrix.CreateTranslation(Cou + d);
			}
		}

		public Matrix Jambe(float s, Vector3 joint) // s : 1 droite, -1 gauche
		{
			float a = AngleJambe(s);
			float saut = s > 0f ? 0.55f - 0.3f * Math.Max(0f, Chute) : -0.4f + 0.15f * Math.Max(0f, Chute);
			a = MathHelper.Lerp(a, saut + 0.12f * MathF.Sin(Temps * 7f + s) * Math.Max(0f, Chute), Air);
			a += 0.4f * Elan * (1f - Pas) * (1f - Air) * -s; // un pas en avant pendant le coup
			float sens = Avant < -0.3f ? -1f : 1f, hanche = MathF.Atan2(Cote * sens, Math.Max(0.35f, Math.Abs(Avant))) * 0.55f * Pas * (1f - Air);
			float ecart = 0.02f + 0.05f * Air + 0.10f * Math.Max(0f, _choc) + 0.03f * Elan;
			return Matrix.CreateTranslation(-joint) * Matrix.CreateRotationX(-a) * Matrix.CreateRotationZ(s * ecart) * Matrix.CreateTranslation(joint)
				* Matrix.CreateRotationY(hanche) * Matrix.CreateTranslation(0f, -Tasse, -Recule * Plie);
		}

		// Le balancement d'un bras libre, autour de son épaule.
		public Matrix Balance(float s, Vector3 epaule)
		{
			float a = -0.72f * Pas * (1f + 0.35f * Course) * MathF.Sin(Phase) * s * (1f - 0.4f * Plie);
			float repos = (1f - Pas) * (1f - Air);
			a += 0.035f * MathF.Sin(Temps * 1.9f + Graine + s) * repos;
			a = MathHelper.Lerp(a, -0.25f + 0.5f * Math.Max(0f, Chute), Air);
			a += s < 0f ? 0.55f * Torsade : 0f; // l'autre bras fait contrepoids
			float ecart = 0.045f + 0.02f * MathF.Sin(Temps * 1.9f + Graine) * repos + 0.05f * Course + Air * (0.2f + 0.95f * Math.Max(0f, Chute) + 0.1f * Math.Max(0f, Chute) * MathF.Sin(Temps * 9f + s)) + 0.25f * Math.Max(0f, _choc);
			return Matrix.CreateTranslation(-epaule) * Matrix.CreateRotationX(-a) * Matrix.CreateRotationZ(s * ecart) * Matrix.CreateTranslation(epaule);
		}

		public Matrix Bras(float s, Vector3 epaule) => Balance(s, epaule) * Matrix.CreateTranslation(-epaule) * Matrix.CreateRotationX(-Penche * 0.7f * Plie) * Matrix.CreateTranslation(epaule) * Haut;
	}
}
