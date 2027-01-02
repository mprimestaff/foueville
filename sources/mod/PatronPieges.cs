using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using TerraVoxel.Physics;

namespace Foueville
{
	// Les grands pièges du Grand Patron : mains géantes, ondes de choc, horloge, morceaux de toit, cercles, feu du burn-out.
	// Ils suivent l'attaque en cours : chaque joueur les dessine et regarde lui-même s'il est touché, donc ce qu'il voit est ce qui frappe.
	public class PatronPieges : ModSystem
	{
		public const float DureeHorloge = 9.4f, Partage = 18f;
		private const float Attente = 1.5f; // l'horloge se montre avant de tourner

		internal static IEnumerable<(Vector3 Ou, float Part, float Rayon, float Apres)> Ronds { get { foreach (Rond r in _ronds) yield return (r.Ou, Math.Clamp(r.Age / r.Delai, 0f, 1f), r.Rayon, r.Age - r.Delai); } }
		private class Rond { public Vector3 Ou; public float Delai, Rayon, Age; public bool Fait; }
		private class Vague { public Vector3 Ou; public float Age; public bool Fait; }
		private static readonly List<Rond> _ronds = new();
		private static readonly List<Vague> _vagues = new();
		private static int _coup = -1, _frappe = -1, _tic = -1, _vagueSol = -1;
		private static float _avant, _feu;
		private static float[] _angles = Array.Empty<float>();
		private static object _cercle, _gerbe, _case0, _case1, _piliers0, _piliers1, _cadran, _trotteuse, _rideau, _flammes, _croix;

		public static void Oublier() { _ronds.Clear(); _vagues.Clear(); (_coup, _frappe, _tic, _vagueSol) = (-1, -1, -1, -1); _angles = Array.Empty<float>(); }
		public override void Unload() { _cercle = _gerbe = _case0 = _case1 = _piliers0 = _piliers1 = _cadran = _trotteuse = _rideau = _flammes = _croix = null; Oublier(); }

		public static (float Pas, int Nombre) Rythme(int phase) => phase switch { 0 => (1.75f, 4), 1 => (1.5f, 5), _ => (1.25f, 7) };
		public const float Impact = 0.72f; // la main touche le toit à cette part du temps

		// ---- Ce que l'hôte pose lui-même ----

		public static void Cercle(Vector3 ou, float delai, float rayon)
		{
			if (!Main.dedServ) { _ronds.Add(new Rond { Ou = ou, Delai = delai, Rayon = rayon }); return; }
			PatronScene.Envoyer(3, p => { PatronScene.Ecrire(p, ou); p.Write(delai); p.Write(rayon); });
		}

		public static void Onde(Vector3 ou)
		{
			if (!Main.dedServ) { _vagues.Add(new Vague { Ou = ou }); return; }
			PatronScene.Envoyer(3, p => { PatronScene.Ecrire(p, ou); p.Write(-1f); p.Write(0f); });
		}

		public static void Recevoir(BinaryReader r)
		{
			Vector3 ou = PatronScene.Lire(r);
			float delai = r.ReadSingle(), rayon = r.ReadSingle();
			if (delai < 0f) _vagues.Add(new Vague { Ou = ou }); else _ronds.Add(new Rond { Ou = ou, Delai = delai, Rayon = rayon });
		}

		// ---- Les règles, les mêmes pour tous ----

		private static uint Hasard(ref uint g) { g ^= g << 13; g ^= g >> 17; g ^= g << 5; return g; }

		public static float DureeSol(int phase) { var (d, n) = Sols(phase); return 0.5f + d * n; }
		private static (float Duree, int Nombre) Sols(int phase) => phase switch { 0 => (2.3f, 3), 1 => (2f, 4), _ => (1.7f, 6) };

		// Les cases qui explosent à cette vague : seize cases, huit parts et deux couronnes. Il en reste toujours de libres, jamais les mêmes que juste avant.
		public static int Danger(float graine, int vague, int phase)
		{
			int libres = 0xFFFF, danger = 0;
			for (int v = 0; v <= vague; v++)
			{
				uint g = (uint)((int)(graine * 64f) * 7919 + v * 104729 + 12345) | 1u;
				for (int i = 0; i < 4; i++) Hasard(ref g);
				int nb = phase switch { 0 => 7, 1 => 5, _ => 4 }, sur = 0;
				for (int essai = 0; essai < 200 && nb > 0; essai++)
				{
					int c = (int)(Hasard(ref g) % 16u);
					if ((sur >> c & 1) != 0 || v > 0 && (libres >> c & 1) != 0) continue; // ce qui était sûr ne l'est plus
					(sur, nb) = (sur | 1 << c, nb - 1);
				}
				(libres, danger) = (sur, 0xFFFF & ~sur);
			}
			return danger;
		}

		public static int Case(Vector3 d) => (int)((MathF.Atan2(d.Z, d.X) / MathF.Tau + 1f) * 8f) % 8 + (d.X * d.X + d.Z * d.Z > Partage * Partage ? 8 : 0);

		// Les angles des aiguilles : d'abord les trotteuses (on saute), puis les grandes (on fuit).
		public static (float[] Petites, float[] Grandes) Aiguilles(float a0, float sens, float t, int phase)
		{
			float u = Math.Max(0f, t - Attente), elan = u < 1f ? u * u * 0.5f : u - 0.5f;
			if (phase == 2 && u > 4f) { float v = Math.Min(u - 4f, 1f); elan = 3.5f + v - v * v - Math.Max(0f, u - 5f); } // en burn-out, l'heure repart en arrière
			int np = phase == 0 ? 2 : phase + 1, ng = phase == 2 ? 2 : 1;
			var p = new float[np]; var g = new float[ng];
			for (int i = 0; i < np; i++) p[i] = a0 + i * MathF.Tau / np - sens * elan * (phase == 2 ? 1.35f : 1.1f);
			for (int i = 0; i < ng; i++) g[i] = a0 + 0.8f + i * MathF.Tau / ng + sens * elan * (phase == 2 ? 0.5f : 0.42f);
			return (p, g);
		}

		// ---- Chaque image, chez le joueur ----

		private static float Force => (Main.masterMode ? 1.6f : Main.expertMode ? 1.3f : 1f) * Renfort.Force(Renfort.Joueurs);

		public static void Toucher(int degats, string comment)
		{
			Player j = Main.LocalPlayer;
			if (j.dead || j.immune || j.creativeGodMode || PatronScene.EnFilm) return;
			j.Hurt(PlayerDeathReason.ByCustomReason(NetworkText.FromLiteral(j.name + " " + comment + ".")), (int)(degats * Force), 0);
		}

		private static void Son(string n, float v = 1f, float ton = 0f) => SoundEngine.PlaySound(new SoundStyle("Foueville/Sons/" + n) { Volume = v, Pitch = ton, MaxInstances = 6 });

		public override void PostUpdateEverything()
		{
			if (Main.dedServ || !Jeu.Pret || Patron.Id < 0) return;
			const float dt = 1f / 60f;
			Vector3 moi = Jeu.Pos;
			bool sol = Jeu.G.Player.OnGround;
			for (int i = _ronds.Count - 1; i >= 0; i--)
			{
				Rond r = _ronds[i];
				r.Age += dt;
				if (!r.Fait && r.Age >= r.Delai)
				{
					r.Fait = true;
					Son("Laser", 0.55f * Pres(r.Ou), Main.rand.NextFloat(-0.2f, 0.2f));
					if (r.Rayon > 6f) { Son("Boum", 0.9f * Pres(r.Ou)); PatronScene.Secouer(0.5f * Pres(r.Ou)); }
					if (Plat(moi, r.Ou) < r.Rayon && moi.Y < r.Ou.Y + 9f && moi.Y > r.Ou.Y - 3f) Toucher(r.Rayon > 6f ? 150 : 105, "a reçu sa lettre de licenciement");
				}
				if (r.Age > r.Delai + 0.5f) _ronds.RemoveAt(i);
			}
			for (int i = _vagues.Count - 1; i >= 0; i--)
			{
				Vague v = _vagues[i];
				float avant = v.Age * 17f;
				v.Age += dt;
				float r = v.Age * 17f, d = Plat(moi, v.Ou);
				if (!v.Fait && d > avant - 0.7f && d < r + 0.7f && sol && Math.Abs(moi.Y - v.Ou.Y) < 1.2f) { v.Fait = true; Toucher(75, "n'a pas sauté à temps"); }
				if (r > 42f) _vagues.RemoveAt(i);
			}
			Mob b = CombatDuPatron.AreneVue == 0 ? null : CombatDuPatron.LePatron();
			if (b == null) { _coup = -1; return; }
			PatronDessin.Suivre(b);
			int coup = PatronDessin.Coup, phase = Math.Clamp(b.Phase, 0, 2);
			float t = PatronDessin.Heure;
			Vector3 cible = (Vector3)CombatDuPatron.Cible.GetValue(b), c = CombatDuPatron.Arene, moiC = moi - c;
			if (coup != _coup) { (_coup, _frappe, _tic, _vagueSol, _avant) = (coup, -1, -1, -1, t); _angles = Array.Empty<float>(); }
			bool dedans = moiC.X * moiC.X + moiC.Z * moiC.Z < 38f * 38f && moiC.Y is > -3f and < 40f;
			if (coup == CombatDuPatron.Mains)
			{
				var (pas, nb) = Rythme(phase);
				int n = (int)MathF.Floor((t - 0.5f) / pas);
				float u = t - 0.5f - n * pas;
				if (n >= 0 && n < nb && n > _frappe && u >= pas * Impact)
				{
					_frappe = n;
					_vagues.Add(new Vague { Ou = new Vector3(cible.X, c.Y, cible.Z) });
					Son("Boum", Pres(cible)); PatronScene.Secouer(0.8f * Pres(cible));
					if (Plat(moi, cible) < 4.6f && moiC.Y < 7f) Toucher(165, "a été écrasé par la main de la direction");
				}
			}
			else if (coup == CombatDuPatron.Horloge && dedans) Tourner(cible.X, cible.Y, t, phase, moiC);
			else if (coup == CombatDuPatron.SolPiege) Exploser(cible.X, t, phase, moiC, dedans);
			else if (coup == CombatDuPatron.Final && dedans)
			{
				if (t is > 2f and < 12f) Tourner(cible.Y, cible.Z, t - 2f, 1, moiC);
				else if (t is > 21.2f and < 32f) Tourner(cible.Y + 1f, -cible.Z, t - 21.2f, 2, moiC);
				int s = (int)t;
				if (t > 2f && s != _tic) { _tic = s; if (t < CombatDuPatron.DureeFinal - 3.5f) Son("Tic", 0.9f, t > 22f ? 0.3f : 0f); }
			}
			if (coup == CombatDuPatron.Horloge && (int)(t * (phase == 2 ? 3f : 2f)) != _tic) { _tic = (int)(t * (phase == 2 ? 3f : 2f)); Son("Tic", 0.8f, _tic % 2 == 0 ? 0f : -0.2f); }
			// En burn-out, le bord du toit brûle.
			if (phase == 2 && coup is not (CombatDuPatron.Colere or CombatDuPatron.Agonie) && dedans && moiC.Y < 2.2f && moiC.X * moiC.X + moiC.Z * moiC.Z > 28f * 28f && (_feu -= dt) <= 0f) { _feu = 0.6f; Toucher(40, "a fait un burn-out"); }
			_avant = t;
		}

		private static float Plat(Vector3 a, Vector3 b) { float x = a.X - b.X, z = a.Z - b.Z; return MathF.Sqrt(x * x + z * z); }
		private static float Pres(Vector3 p) => Math.Clamp(1.25f - Vector3.Distance(p, Jeu.Pos) / 60f, 0f, 1f);

		private static void Tourner(float a0, float sens, float t, int phase, Vector3 moi)
		{
			if (t > DureeHorloge) { _angles = Array.Empty<float>(); return; }
			var (p, g) = Aiguilles(a0, sens, t, phase);
			float r = MathF.Sqrt(moi.X * moi.X + moi.Z * moi.Z), a = MathF.Atan2(moi.Z, moi.X);
			var vus = new float[p.Length + g.Length];
			for (int i = 0; i < vus.Length; i++)
			{
				bool petite = i < p.Length;
				float e = vus[i] = MathHelper.WrapAngle(a - (petite ? p[i] : g[i - p.Length]));
				if (t < Attente || r < 2.5f) continue;
				bool passe = _angles.Length == vus.Length && MathF.Abs(e) < 0.6f && MathF.Abs(_angles[i]) < 0.6f && MathF.Sign(e) != MathF.Sign(_angles[i]);
				if (!passe && MathF.Abs(e) * r > 0.55f) continue;
				if (moi.Y < (petite ? 0.95f : 13.5f)) Toucher(petite ? 85 : 130, petite ? "n'a pas vu l'heure passer" : "a été rattrapé par l'heure");
			}
			_angles = vus;
		}

		private static void Exploser(float graine, float t, int phase, Vector3 moi, bool dedans)
		{
			var (duree, nb) = Sols(phase);
			int n = (int)MathF.Floor((t - 0.5f) / duree);
			float u = t - 0.5f - n * duree;
			if (n < 0 || n >= nb) return;
			if (n != _vagueSol && u < duree * 0.5f) { _vagueSol = n; Son("Alerte", 0.5f, n * 0.05f); }
			if (_frappe < n && u >= duree - 0.55f) { _frappe = n; Son("Boum", 0.8f, 0.2f); Son("Laser", 0.7f, -0.3f); PatronScene.Secouer(0.6f); }
			if (dedans && u >= duree - 0.55f && u < duree - 0.12f && moi.Y < 15f && (Danger(graine, n, phase) >> Case(moi) & 1) != 0) Toucher(140, "a été restructuré");
		}

		// ---- Le dessin ----

		private static readonly Color R1 = new(236, 68, 255), R2 = new(255, 190, 255), C1 = new(40, 204, 255), C2 = new(200, 250, 255);

		// Un arc plat, posé sur le toit.
		private static void Arc(List<Grappins.Quad> f, float r0, float r1, float a0, float a1, float teinte, float y = 0f, int pas = 6)
		{
			for (int i = 0; i < pas; i++)
			{
				float a = MathHelper.Lerp(a0, a1, i / (float)pas), b = MathHelper.Lerp(a0, a1, (i + 1f) / pas);
				Vector3 P(float t, float r) => new(MathF.Cos(t) * r, y, MathF.Sin(t) * r);
				f.Add(new Grappins.Quad { A = P(a, r0), B = P(a, r1), C = P(b, r1), D = P(b, r0), N = Vector3.Up, X = teinte, Y = 0.5f });
			}
		}

		internal static List<Grappins.Quad> UnCercle()
		{
			var f = new List<Grappins.Quad>();
			Arc(f, 0.93f, 1f, 0f, MathF.Tau, 0.25f, 0f, 40);
			for (int i = 0; i < 12; i++) Arc(f, 0.80f, 0.86f, i * MathF.Tau / 12f, (i + 0.5f) * MathF.Tau / 12f, 0.75f, 0f, 2);
			return f;
		}

		internal static List<Grappins.Quad> UneGerbe(int nb, float dedans, float dehors, float a0, float a1, float gros, int graine)
		{
			var f = new List<Grappins.Quad>();
			var h = new Random(graine);
			for (int i = 0; i < nb; i++)
			{
				float r = MathF.Sqrt(MathHelper.Lerp(dedans * dedans, dehors * dehors, (float)h.NextDouble())), a = MathHelper.Lerp(a0, a1, (float)h.NextDouble()), y = 0.35f + 0.65f * (float)h.NextDouble(), g = gros * (0.6f + 0.8f * (float)h.NextDouble());
				Grappins.Cube(f, new Vector3(MathF.Cos(a) * r, y * 0.5f, MathF.Sin(a) * r), new Vector3(g, y * 0.5f, g), i % 3 == 0 ? 0.75f : 0.25f);
			}
			return f;
		}

		// Une case du toit : son contour, et des traits serrés à l'intérieur.
		internal static List<Grappins.Quad> UneCase(float r0, float r1)
		{
			var f = new List<Grappins.Quad>();
			const float a0 = 0.012f, a1 = MathF.Tau / 8f - 0.012f;
			Arc(f, r0, r0 + 0.35f, a0, a1, 0.75f); Arc(f, r1 - 0.35f, r1, a0, a1, 0.75f);
			for (float r = r0 + 1f; r < r1 - 0.8f; r += 1.1f) Arc(f, r, r + 0.5f, a0 + 0.03f, a1 - 0.03f, 0.25f);
			foreach (float a in new[] { a0, a1 - 0.35f / r1 }) Arc(f, r0, r1, a, a + 0.35f / r1, 0.75f, 0f, 1);
			return f;
		}

		internal static List<Grappins.Quad> UnCadran()
		{
			var f = new List<Grappins.Quad>();
			Arc(f, 33f, 33.5f, 0f, MathF.Tau, 0.25f, 0f, 72);
			for (int i = 0; i < 60; i++) { float a = i * MathF.Tau / 60f, d = i % 5 == 0 ? 0.028f : 0.007f; Arc(f, i % 5 == 0 ? 28.5f : 31.3f, 32.6f, a - d, a + d, i % 5 == 0 ? 0.75f : 0.25f, 0f, 1); }
			Arc(f, 0f, 2.3f, 0f, MathF.Tau, 0.75f, 0f, 20);
			return f;
		}

		internal static List<Grappins.Quad> UneTrotteuse()
		{
			var f = new List<Grappins.Quad>();
			Grappins.Cube(f, new Vector3(18f, 0.5f, 0f), new Vector3(16f, 0.2f, 0.2f), 0.75f);
			Grappins.Cube(f, new Vector3(18f, 0.5f, 0f), new Vector3(15.9f, 0.34f, 0.1f), 0.25f);
			Grappins.Cube(f, new Vector3(18f, 0.04f, 0f), new Vector3(16f, 0.02f, 0.45f), 0.25f);
			for (int i = 0; i < 6; i++) Grappins.Cube(f, new Vector3(5f + i * 5.8f, 0.5f, 0f), new Vector3(0.28f, 0.45f, 0.32f), 0.25f);
			return f;
		}

		internal static List<Grappins.Quad> UnRideau()
		{
			var f = new List<Grappins.Quad>();
			for (float x = 2.5f; x < 34f; x += 1.25f) Grappins.Cube(f, new Vector3(x, 7f, 0f), new Vector3(0.11f, 7f, 0.11f), 0.25f);
			foreach (float y in new[] { 0.15f, 3.5f, 7f, 10.5f, 14f }) Grappins.Cube(f, new Vector3(18f, y, 0f), new Vector3(16f, 0.13f, 0.15f), 0.75f);
			Grappins.Cube(f, new Vector3(18f, 0.04f, 0f), new Vector3(16f, 0.02f, 0.6f), 0.75f);
			return f;
		}

		private static void Preparer()
		{
			if (_cercle != null) return;
			const float s = MathF.Tau / 8f;
			_cercle = Vie.Corps(UnCercle(), 1.2f, R1, R2); _gerbe = Vie.Corps(UneGerbe(26, 0f, 0.95f, 0f, MathF.Tau, 0.05f, 3), 1.6f, R1, R2);
			_case0 = Vie.Corps(UneCase(0.6f, Partage), 20f, R1, R2); _case1 = Vie.Corps(UneCase(Partage, 34.4f), 36f, R1, R2);
			_piliers0 = Vie.Corps(UneGerbe(40, 1f, Partage - 0.3f, 0.02f, s - 0.02f, 0.08f, 5), 20f, R1, R2); _piliers1 = Vie.Corps(UneGerbe(70, Partage + 0.3f, 34f, 0.02f, s - 0.02f, 0.1f, 6), 36f, R1, R2);
			_cadran = Vie.Corps(UnCadran(), 35f, C1, C2); _trotteuse = Vie.Corps(UneTrotteuse(), 36f, C1, C2); _rideau = Vie.Corps(UnRideau(), 38f, R1, R2);
			_flammes = Vie.Corps(UneGerbe(300, 28.6f, 35.5f, 0f, MathF.Tau, 0.2f, 9), 37f, new(255, 96, 40), new(255, 214, 120));
			var x = new List<Grappins.Quad>(); Grappins.Cube(x, new Vector3(0f, 0.9f, 0f), new Vector3(0.16f, 0.5f, 0.16f), 0.75f); Grappins.Cube(x, new Vector3(0f, 0.3f, 0f), new Vector3(0.5f, 0.12f, 0.5f), 0.25f); Grappins.Cube(x, new Vector3(0f, 0.05f, 0f), new Vector3(0.28f, 0.12f, 0.28f), 0.25f);
			_croix = Vie.Corps(x, 1.5f, R1, R2);
		}

		public static void Peindre(Mob b, Vector3 oeil, Action<object, int, Matrix, Vector3> dessin)
		{
			Preparer();
			Vector3 c = CombatDuPatron.Arene - oeil;
			float h = Main.GlobalTimeWrappedHourly;
			foreach (Rond r in _ronds)
			{
				float q = Math.Clamp(r.Age / r.Delai, 0f, 1f), bat = 0.75f + 0.25f * MathF.Sin(h * (20f + 30f * q));
				Vector3 o = r.Ou - oeil + Vector3.Up * 0.07f;
				if (r.Age < r.Delai)
				{
					dessin(_cercle, 0, Matrix.CreateScale(r.Rayon) * Matrix.CreateRotationY(h * 1.5f) * Matrix.CreateTranslation(o), Vector3.One * bat);
					dessin(_cercle, 0, Matrix.CreateScale(r.Rayon * q) * Matrix.CreateTranslation(o + Vector3.Up * 0.02f), Vector3.One * bat);
				}
				else dessin(_gerbe, 0, Matrix.CreateScale(r.Rayon, 11f * (1f - (r.Age - r.Delai) * 1.9f), r.Rayon) * Matrix.CreateTranslation(o), Vector3.One);
			}
			foreach (Vague v in _vagues)
			{
				float r = v.Age * 17f;
				Vector3 o = v.Ou - oeil;
				dessin(_cercle, 0, Matrix.CreateScale(r) * Matrix.CreateTranslation(o + Vector3.Up * 0.1f), Vector3.One);
				dessin(_cercle, 0, Matrix.CreateScale(r * 0.985f) * Matrix.CreateTranslation(o + Vector3.Up * 0.75f), Vector3.One);
				dessin(_cercle, 0, Matrix.CreateScale(r * 0.95f) * Matrix.CreateRotationY(0.2f) * Matrix.CreateTranslation(o + Vector3.Up * 0.4f), Vector3.One * 0.7f);
			}
			foreach (var (id, reste) in PatronScene.Vires)
				if (PatronScene.Place(id) is { } p)
				{
					Vector3 o = p - oeil;
					dessin(_croix, 0, Matrix.CreateScale(1.1f) * Matrix.CreateRotationY(h * 4f) * Matrix.CreateTranslation(o + Vector3.Up * (3.7f + 0.3f * MathF.Sin(h * 9f))), Vector3.One);
					dessin(_cercle, 0, Matrix.CreateScale(9f) * Matrix.CreateRotationY(-h) * Matrix.CreateTranslation(o + Vector3.Up * 0.08f), Vector3.One * (0.5f + 0.3f * MathF.Sin(h * 12f)));
				}
			if (b == null) return;
			int coup = PatronDessin.Coup, phase = Math.Clamp(b.Phase, 0, 2);
			float t = PatronDessin.Heure;
			var cible = (Vector3)CombatDuPatron.Cible.GetValue(b);
			if (coup == CombatDuPatron.Mains) MainGeante(cible, t, phase, oeil, dessin);
			else if (coup == CombatDuPatron.Horloge) Cadran(cible.X, cible.Y, t, phase, c, h, dessin);
			else if (coup == CombatDuPatron.SolPiege) Cases(cible.X, t, phase, c, h, dessin);
			else if (coup == CombatDuPatron.Final)
			{
				if (t is > 2f and < 12f) Cadran(cible.Y, cible.Z, t - 2f, 1, c, h, dessin);
				else if (t is > 21.2f and < 32f) Cadran(cible.Y + 1f, -cible.Z, t - 21.2f, 2, c, h, dessin);
			}
			if (phase == 2 && coup is not (CombatDuPatron.Colere or CombatDuPatron.Agonie))
				for (int i = 0; i < 2; i++)
					dessin(_flammes, 0, Matrix.CreateScale(1f, 2.1f + 0.9f * MathF.Sin(h * (7f + 4f * i) + i * 2f), 1f) * Matrix.CreateRotationY(i * 0.37f + 0.05f * MathF.Floor(h * 9f)) * Matrix.CreateTranslation(c), Vector3.One * (1f - 0.2f * i));
		}

		private static void Cadran(float a0, float sens, float t, int phase, Vector3 c, float h, Action<object, int, Matrix, Vector3> dessin)
		{
			if (t > DureeHorloge) return;
			float vu = Math.Clamp(t * 1.5f, 0f, 1f) * Math.Clamp((DureeHorloge - t) * 3f, 0f, 1f);
			dessin(_cadran, 0, Matrix.CreateScale(vu, 1f, vu) * Matrix.CreateTranslation(c + Vector3.Up * 0.09f), Vector3.One * 0.9f);
			var (p, g) = Aiguilles(a0, sens, t, phase);
			bool attend = t < Attente;
			if (attend && MathF.Sin(h * 26f) < -0.2f) return; // elles clignotent avant de partir
			foreach (float a in p) dessin(_trotteuse, 0, Matrix.CreateScale(vu, attend ? 0.3f : 1f, 1f) * Matrix.CreateRotationY(-a) * Matrix.CreateTranslation(c), Vector3.One);
			foreach (float a in g) dessin(_rideau, 0, Matrix.CreateScale(vu, attend ? 0.06f : Math.Clamp((t - Attente) * 3f, 0.06f, 1f), 1f) * Matrix.CreateRotationY(-a) * Matrix.CreateTranslation(c), Vector3.One * (0.85f + 0.15f * MathF.Sin(h * 30f)));
		}

		private static void Cases(float graine, float t, int phase, Vector3 c, float h, Action<object, int, Matrix, Vector3> dessin)
		{
			var (duree, nb) = Sols(phase);
			int n = (int)MathF.Floor((t - 0.5f) / duree);
			float u = t - 0.5f - n * duree;
			if (n < 0 || n >= nb) return;
			int danger = Danger(graine, n, phase);
			bool feu = u >= duree - 0.55f;
			float clair = feu ? 1f : 0.35f + 0.5f * (u / duree) + 0.25f * MathF.Sin(h * (10f + 24f * u / duree));
			for (int i = 0; i < 16; i++)
			{
				if ((danger >> i & 1) == 0) continue;
				Matrix p = Matrix.CreateRotationY(-(i % 8) * MathF.Tau / 8f);
				dessin(i < 8 ? _case0 : _case1, 0, p * Matrix.CreateTranslation(c + Vector3.Up * 0.11f), Vector3.One * clair);
				if (feu) dessin(i < 8 ? _piliers0 : _piliers1, 0, Matrix.CreateScale(1f, 15f * Math.Clamp((duree - u) * 2.6f, 0f, 1f), 1f) * p * Matrix.CreateTranslation(c), Vector3.One);
			}
		}

		// Sa propre main, six fois plus grande : elle suit sa cible, s'arrête, puis s'abat.
		private static void MainGeante(Vector3 cible, float t, int phase, Vector3 oeil, Action<object, int, Matrix, Vector3> dessin)
		{
			if (Sculptures.Piece3D(10) is not { } m) return;
			var (pas, nb) = Rythme(phase);
			int n = (int)MathF.Floor((t - 0.5f) / pas);
			float u = (t - 0.5f - n * pas) / pas;
			if (n < 0 || n >= nb) return;
			float sol = CombatDuPatron.Arene.Y, haut = u < 0.5f ? MathHelper.Lerp(26f, 13f, MathF.Min(1f, u * 3f)) : u < Impact - 0.1f ? 13f + 3f * (u - 0.5f) / (Impact - 0.6f) : u < Impact ? MathHelper.Lerp(16f, 0f, MathF.Pow((u - Impact + 0.1f) / 0.1f, 2f)) : u < 0.86f ? 0f : 30f * (u - 0.86f) / 0.14f;
			Vector3 ou = new(cible.X, sol, cible.Z);
			if (u < Impact) { float r = 4.6f; dessin(_cercle, 0, Matrix.CreateScale(r) * Matrix.CreateRotationY(Main.GlobalTimeWrappedHourly * 3f) * Matrix.CreateTranslation(ou - oeil + Vector3.Up * 0.12f), Vector3.One); dessin(_cercle, 0, Matrix.CreateScale(r * Math.Clamp(u / Impact, 0.05f, 1f)) * Matrix.CreateTranslation(ou - oeil + Vector3.Up * 0.14f), Vector3.One); }
			bool un = n % 2 == 0, poing = n % 3 == 2;
			string s = un ? "1" : "2";
			float cote = un ? 1f : -1f, e = 0.5f;
			Vector3 d = ou - CombatDuPatron.Arene; d.Y = 0f;
			float cap = d.LengthSquared() > 1f ? MathF.Atan2(d.X, -d.Z) : 0f;
			var av = new Vector3(MathF.Sin(cap), 0f, -MathF.Cos(cap));
			Vector3 co = Vector3.Cross(av, Vector3.Up);
			int iMain = Array.IndexOf(m.Noms, "main" + s), iDoigts = Array.IndexOf(m.Noms, "doigts" + s), iPouce = Array.IndexOf(m.Noms, "pouce" + s);
			if (iMain < 0 || iDoigts < 0 || iPouce < 0) return;
			// À plat : les doigts partent vers l'avant. En poing : la main reste droite et les doigts se referment.
			Matrix main = Matrix.CreateTranslation(-m.Pivots[iMain]) * (poing ? Matrix.Identity : Matrix.CreateRotationZ(MathHelper.ToRadians(-82f))) * Matrix.CreateTranslation(0f, poing ? 17f : 9f, 0f) * Matrix.CreateScale(e)
				* new Matrix(av.X, av.Y, av.Z, 0, 0, 1, 0, 0, co.X, co.Y, co.Z, 0, 0, 0, 0, 1) * Matrix.CreateTranslation(ou - oeil + Vector3.Up * haut - (poing ? Vector3.Zero : av * -5.5f));
			for (int o = 0; o < m.Tranches.Length; o++)
			{
				int k = m.Tranches[o];
				if (k < 0) continue;
				string nom = m.Noms[k];
				Matrix p;
				if (k == iMain || nom == "neonmain" + s) p = main;
				else if (k == iDoigts) p = Matrix.CreateTranslation(-m.Pivots[k]) * Matrix.CreateRotationZ(MathHelper.ToRadians(poing ? 158f : -14f)) * Matrix.CreateTranslation(m.Pivots[k]) * main;
				else if (k == iPouce) p = Matrix.CreateTranslation(-m.Pivots[k]) * Matrix.CreateRotationX(MathHelper.ToRadians(cote * (poing ? 40f : -25f))) * Matrix.CreateTranslation(m.Pivots[k]) * main;
				else continue;
				dessin(m.Corps, o, p, nom.StartsWith("neon") ? Vector3.One : new Vector3(0.95f));
			}
		}
	}
}
