using System;
using System.Collections.Generic;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Physics;
using TerraVoxel.Rendering;

namespace Foueville
{
	// Ce qu'on voit du Grand Patron : ses gestes, son chapeau qui vole, ses pixels, ses dossiers et la barrière de son arène.
	public class PatronDessin : ModSystem
	{
		private delegate bool OrigTir(object soi, in Shot s, int id, Vector3 ou, float fin);
		private delegate bool HookTir(OrigTir orig, object soi, in Shot s, int id, Vector3 ou, float fin);
		private static object _cyan, _rose, _dossier, _barriere, _trait, _cercle, _flamme;
		private static int[] _types;

		public override void Load()
		{
			if (Main.dedServ) return;
			Protection.Brancher(typeof(EntityRenderer), "DrawGuardShot", (HookTir)Tir, typeof(Shot).MakeByRefType(), typeof(int), typeof(Vector3), typeof(float));
		}

		public override void Unload() { _cyan = _rose = _dossier = _barriere = _trait = _cercle = _flamme = _mug = null; _types = null; }

		private static readonly Color C1 = new(40, 204, 255), C2 = new(208, 252, 255), R1 = new(236, 68, 255), R2 = new(255, 220, 255);

		// Un pixel de néon : un cube et trois barres claires qui le traversent.
		internal static List<Grappins.Quad> Pixel()
		{
			var f = new List<Grappins.Quad>();
			Grappins.Cube(f, Vector3.Zero, new Vector3(0.27f), 0.25f);
			for (int a = 0; a < 3; a++) Grappins.Cube(f, Vector3.Zero, new Vector3(a == 0 ? 0.33f : 0.13f, a == 1 ? 0.33f : 0.13f, a == 2 ? 0.33f : 0.13f), 0.75f);
			return f;
		}

		// Une chemise cartonnée, ses feuilles qui dépassent et un onglet.
		internal static List<Grappins.Quad> Chemise()
		{
			var f = new List<Grappins.Quad>();
			void C(float x, float y, float z, float a, float b, float d, int c) => Grappins.Cube(f, new Vector3(x, y, z), new Vector3(a, b, d), (c + 0.5f) / 5f);
			C(0f, 0f, -0.07f, 0.5f, 0.64f, 0.03f, 0); C(0f, -0.04f, 0.07f, 0.5f, 0.6f, 0.03f, 1); C(0.02f, 0.05f, 0f, 0.44f, 0.62f, 0.045f, 2); C(-0.26f, 0.68f, -0.07f, 0.18f, 0.07f, 0.03f, 3);
			for (int i = 0; i < 3; i++) C(-0.05f, 0.25f - i * 0.17f, 0.105f, 0.3f - i * 0.05f, 0.03f, 0.01f, 4);
			return f;
		}

		// La barrière : trois lignes de néon autour de la salle de réunion, et douze poteaux.
		internal static List<Grappins.Quad> Barriere()
		{
			var f = new List<Grappins.Quad>();
			const int n = 72;
			float r = CombatDuPatron.Rayon;
			void Barre(Vector3 a, Vector3 b, float e, float teinte)
			{
				Vector3 x = Vector3.Normalize(b - a), y = Vector3.Up, z = Vector3.Cross(x, y), m = (a + b) * 0.5f;
				float l = (b - a).Length() * 0.5f;
				void Face(Vector3 o, Vector3 u, Vector3 v) { Vector3 no = Vector3.Normalize(o); f.Add(new Grappins.Quad { A = m + o - u - v, B = m + o + u - v, C = m + o + u + v, D = m + o - u + v, N = no, X = teinte }); }
				Face(z * e, x * l, y * e); Face(-z * e, x * l, -y * e); Face(y * e, x * l, -z * e); Face(-y * e, x * l, z * e);
			}
			for (int i = 0; i < n; i++)
			{
				float a = i * MathF.Tau / n, b = (i + 0.72f) * MathF.Tau / n;
				Vector3 P(float t, float h) => new(MathF.Cos(t) * r, h, MathF.Sin(t) * r);
				Barre(P(a, 0.3f), P(b, 0.3f), 0.09f, 0.25f);
				Barre(P(a, 7f), P(b, 7f), 0.07f, 0.75f);
				Barre(P(a, 14f), P(b, 14f), 0.09f, 0.25f);
				if (i % 6 == 0) { Grappins.Cube(f, P(a, 7f), new Vector3(0.22f, 7.6f, 0.22f), 0.25f); Grappins.Cube(f, P(a, 15f), new Vector3(0.5f), 0.75f); }
			}
			return f;
		}

		internal static List<Grappins.Quad> Cercle()
		{
			var f = new List<Grappins.Quad>();
			for (int i = 0; i < 32; i++) { float a = i * MathF.Tau / 32f; Grappins.Cube(f, new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)), new Vector3(0.05f, 0.02f, 0.05f), i % 4 < 2 ? 0.25f : 0.75f); }
			return f;
		}

		internal static List<Grappins.Quad> Cube1() { var f = new List<Grappins.Quad>(); Grappins.Cube(f, Vector3.Zero, new Vector3(0.5f), 0.25f); return f; }

		private static void Preparer()
		{
			if (_cyan != null) return;
			_cyan = Vie.Corps(Pixel(), 0.6f, C1, C2); _rose = Vie.Corps(Pixel(), 0.6f, R1, R2);
			_dossier = Vie.Corps(Chemise(), 1f, new(24, 150, 200), new(52, 196, 244), new(246, 248, 255), new(236, 68, 255), new(150, 160, 190));
			_barriere = Vie.Corps(Barriere(), 64f, C1, R1);
			_trait = Vie.Corps(Cube1(), 1f, R1, R1); _cercle = Vie.Corps(Cercle(), 1.2f, R1, C1); _flamme = Vie.Corps(Cube1(), 1f, C2, C2);
		}

		private static bool Tir(OrigTir orig, object soi, in Shot s, int id, Vector3 ou, float fin)
		{
			_types ??= new[] { CombatDuPatron.Tir(0), CombatDuPatron.Tir(1), CombatDuPatron.Tir(2), CombatDuPatron.Tir(3) };
			int n = Array.IndexOf(_types, id);
			if (n < 0) return Armes.Peindre(soi, in s, id, ou, fin) || orig(soi, in s, id, ou, fin);
			if (Toupies._dessiner == null || ou.LengthSquared() > fin * fin) return true;
			Preparer();
			float a = s.Age, naissance = Math.Clamp(a * 9f, 0.2f, 1f);
			Matrix p;
			object c = n == 0 ? _cyan : n == 1 ? _rose : _dossier;
			if (n < 2) p = Matrix.CreateScale(naissance) * Matrix.CreateRotationX(a * 7f) * Matrix.CreateRotationY(a * 5f + s.Serial);
			else if (n == 2) p = Matrix.CreateScale(1.25f * naissance) * Matrix.CreateRotationZ(0.5f * MathF.Sin(a * 5f + s.Serial)) * Matrix.CreateRotationX(0.35f * MathF.Cos(a * 4f + s.Serial)) * Matrix.CreateRotationY(s.Serial * 1.7f + a * 2f);
			else
			{
				ChapeauEnVol(ou, a * 17f, 0.25f, (corps, i, m, l) => Toupies._dessiner.Invoke(soi, new[] { corps, i, m, l, (object)1f }));
				return true;
			}
			Toupies._dessiner.Invoke(soi, new[] { c, 0, p * Matrix.CreateTranslation(ou), (object)Vector3.One, (object)1f });
			return true;
		}

		internal static void ChapeauEnVol(Vector3 ou, float tour, float penche, Action<object, int, Matrix, Vector3> dessin, float taille = 1f)
		{
			if (Sculptures.Piece3D(12) is not { } h) return;
			Matrix m = Matrix.CreateScale(h.Echelle / 16f * taille) * Matrix.CreateRotationY(tour) * Matrix.CreateRotationX(penche) * Matrix.CreateTranslation(ou);
			for (int i = 0; i < h.Tranches.Length; i++) dessin(h.Corps, i, m, Vector3.One);
		}

		// ---- Dans le décor : barrière, avertissements, flamme, chapeau qui revient, et le trophée sur la fontaine ----

		public static void Peindre(Vector3 oeil, Action<object, int, Matrix, Vector3> dessin)
		{
			if (Patron.Id < 0) return;
			PatronApparition.Peindre(oeil, dessin);
			Humeur.Peindre(oeil, dessin);
			Ascenseurs.Peindre(oeil, dessin);
			if (Siege.Debout) Meubles.Peindre(oeil, dessin);
			Failles.Peindre(oeil, dessin);
			Rachat.Peindre(oeil, dessin);
			float h = Main.GlobalTimeWrappedHourly;
			if (Etat.PatronBattu && Fontaine.Debout)
			{
				Vector3 f = new Vector3(Etat.X + 0.5f, Etat.Sol + 12.2f + 0.25f * MathF.Sin(h * 1.3f), Etat.Z + 0.5f) - oeil;
				if (f.LengthSquared() < 110f * 110f) ChapeauEnVol(f, h * 0.7f, 0.12f, dessin, 0.62f);
			}
			Mob b = CombatDuPatron.AreneVue == 0 ? null : CombatDuPatron.LePatron();
			if (Deux.Actif) return; // tout est dessiné à plat
			PatronSalle.Peindre(b, oeil, dessin);
			PatronPieges.Peindre(b, oeil, dessin);
			if (b == null) { _vu = false; if (Meurt) { Preparer(); Chute(oeil, dessin); } return; }
			_mort = -1f;
			Suivre(b);
			Preparer();
			Vector3 c = CombatDuPatron.Arene - oeil;
			if (c.LengthSquared() > 200f * 200f) return;
			if (!PatronScene.EnFilm) dessin(_barriere, 0, Matrix.CreateRotationY(h * 0.05f) * Matrix.CreateTranslation(c), Vector3.One * (0.82f + 0.18f * MathF.Sin(h * 3f)));
			int coup = (int)CombatDuPatron.Etape.GetValue(b);
			float t = _t;
			Vector3 cible = (Vector3)CombatDuPatron.Cible.GetValue(b), pied = b.Position;
			if (coup == CombatDuPatron.Poing && t < 1f && t > 0.15f) // le couloir où il va passer
			{
				Vector3 de = pied + Vector3.Up * 3f, v = cible - pied - Vector3.Up * 5.5f;
				if (v.LengthSquared() > 1f)
				{
					v = Vector3.Normalize(v);
					Vector3 x = Vector3.Normalize(Vector3.Cross(Vector3.Up, v));
					float l = 27f * Math.Clamp((t - 0.15f) * 4f, 0f, 1f), e = 0.10f + 0.05f * MathF.Sin(h * 40f);
					foreach (float s in new[] { -2.6f, 2.6f })
						dessin(_trait, 0, Matrix.CreateScale(e, e, l) * new Matrix(x.X, x.Y, x.Z, 0, 0, 1, 0, 0, v.X, v.Y, v.Z, 0, 0, 0, 0, 1) * Matrix.CreateTranslation(de + v * l * 0.5f + x * s - oeil), Vector3.One);
				}
			}
			if (coup == CombatDuPatron.Chapeau)
			{
				float u = t % 2.7f;
				if (u is > 0.75f and < 1.65f) // l'endroit où le chapeau va exploser
				{
					float r = 1.2f + 3.2f * (1.65f - u) / 0.9f;
					dessin(_cercle, 0, Matrix.CreateScale(r, 3f, r) * Matrix.CreateRotationY(h * 4f) * Matrix.CreateTranslation(cible - oeil), Vector3.One);
				}
				else if (u is >= 1.65f and < 2.35f) // il revient se poser sur sa tête
				{
					float k = (u - 1.65f) / 0.7f; k = k * k * (3f - 2f * k);
					ChapeauEnVol(Vector3.Lerp(cible, pied + Vector3.Up * 11.2f * _taille, k) + Vector3.Up * 4f * MathF.Sin(k * MathF.PI) - oeil, h * 15f, 0.3f * (1f - k), dessin);
				}
			}
			if (coup == CombatDuPatron.Pause && t is > 0.3f and < 4f)
			{
				_mug ??= Vie.Corps(Tasse(), 8f, new(246, 248, 255), new(70, 36, 20), new(236, 68, 255), new(40, 44, 66));
				Vector3 ou = Vector3.Transform(new Vector3(13f, 22f, -48f), _tasse) + _oeilTasse - oeil + Vector3.Up * 0.75f * _taille; // dans sa main, toujours droite
				dessin(_mug, 0, Matrix.CreateScale(0.125f * _taille) * Matrix.CreateRotationY(-_cap) * Matrix.CreateTranslation(ou), Vector3.One);
				for (int i = 0; i < 3; i++) { float z = (h * 0.7f + i / 3f) % 1f; dessin(_flamme, 0, Matrix.CreateScale(0.16f * (1f - z)) * Matrix.CreateTranslation(ou + new Vector3(MathF.Sin(h * 2f + i) * 0.15f, 0.6f + z * 1.3f, 0f)), Vector3.One * 0.8f); }
			}
			if (coup == CombatDuPatron.Agonie) return;
			for (int i = 0; i < 4; i++) // la flamme de son réacteur
			{
				float g = 0.85f - i * 0.19f, bat = 0.85f + 0.25f * MathF.Sin(h * (27f + i * 7f) + i);
				dessin(_flamme, 0, Matrix.CreateRotationY(h * (3f + i)) * Matrix.CreateScale(g * bat, 0.62f * bat, g * bat) * Matrix.CreateScale(_taille) * Matrix.CreateTranslation(pied + Vector3.Up * (1.9f - i * 0.5f * bat) * _taille - oeil), Vector3.One * (1f - i * 0.06f));
			}
		}

		// ---- Ses gestes ----

		private static readonly float[] _p = new float[13], _v = new float[13];
		private static bool _vu, _sansChapeau;
		private static float _t, _toupie, _cap;
		private static int _coup = -1;
		private static double _quand;
		private static readonly System.Diagnostics.Stopwatch _montre = System.Diagnostics.Stopwatch.StartNew();
		public static void Oublier() { _vu = false; _coup = -1; (_mort, _taille) = (-1f, 1f); }

		private static float Doux(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0f, 1f); return x * x * (3f - 2f * x); }

		// Ce que ses bras, son buste et sa tête visent à cet instant.
		internal static float[] Viser(int coup, float t, float h)
		{
			float s = MathF.Sin(h * 1.6f), b1 = 6f + 4f * s, e1 = 12f, a1 = 20f, d1 = 18f, b2 = 6f + 4f * MathF.Sin(h * 1.6f + 0.8f), e2 = 12f, a2 = 20f, d2 = 18f, pe = 1.5f * MathF.Sin(h * 1.1f), to = 0f, ro = 1.5f * s, te = 0f, ba = 6f;
			switch (coup)
			{
				case CombatDuPatron.Arrive when t < 6.5f: // il tombe les bras levés, touche le toit un genou à terre, puis se relève
				{
					float k = Doux(5.15f, 5.32f, t), f = Doux(6f, 6.5f, t), v = 1f - k, z = k * (1f - f);
					(b1, a1, e1, d1) = (150f * v + 62f * z + b1 * f, 20f + 30f * z, -34f * v + 10f * z + 12f * f, 95f * z + 18f * f);
					(b2, a2, e2, d2) = (150f * v - 46f * z + b2 * f, 20f + 20f * z, -34f * v + 30f * z + 12f * f, 18f);
					(pe, te, ba) = (-34f * z, 26f * z - 16f * v, 70f * v + 20f * z);
					break;
				}
				case CombatDuPatron.Arrive: // les bras croisés dans le dos, puis il montre sa montre
				{
					t -= 6.5f;
					float k = Doux(0.4f, 0.9f, t) * (1f - Doux(2.6f, 3.1f, t));
					(b1, a1, e1, d1) = (MathHelper.Lerp(-22f, 62f, k), MathHelper.Lerp(28f, 74f, k), MathHelper.Lerp(4f, -18f, k), 62f);
					(b2, a2, e2, d2) = (MathHelper.Lerp(-22f, 74f, k), MathHelper.Lerp(28f, 40f, k), MathHelper.Lerp(4f, -10f, k), 20f);
					(te, ba) = (-10f * k, 18f);
					break;
				}
				case CombatDuPatron.Colere:
				{
					float k = Doux(0f, 0.9f, t), x = Doux(1.45f, 1.6f, t), tr = 4f * MathF.Sin(h * 55f) * (1f - x);
					(b1, b2, e1, e2, a1, a2, d1, d2) = (40f * k + tr - 22f * x, 40f * k - tr - 22f * x, 20f + 78f * x, 20f + 78f * x, 95f * k - 80f * x, 95f * k - 80f * x, 90f - 90f * x, 90f - 90f * x);
					(pe, te, ba) = (-16f * k + 24f * x, 18f * x - 12f * k, 40f * x);
					break;
				}
				case CombatDuPatron.Pixels:
				{
					float k = Doux(0.1f, 0.6f, t), tir = t > 0.7f ? (t - 0.7f) / 0.13f : -1f, r1 = 0f, r2 = 0f;
					if (tir >= 0f && tir < 18f) { float q = tir % 2f; r1 = MathF.Max(0f, 1f - q * 1.3f); r2 = MathF.Max(0f, 1f - MathF.Abs(q - 1f) * 1.3f) * (q >= 1f ? 1f : 0f); }
					(b1, b2, a1, a2, e1, e2, d1, d2) = (88f * k + 16f * r1, 88f * k + 16f * r2, 6f + 30f * r1, 6f + 30f * r2, 6f, 6f, -8f, -8f);
					pe = 3f * k;
					break;
				}
				case CombatDuPatron.Poing:
				{
					float k = Doux(0f, 0.6f, t), x = Doux(0.92f, 1.04f, t), fin = Doux(1.7f, 2.2f, t);
					(b1, a1, d1, e1) = (MathHelper.Lerp(-72f * k, 96f, x) * (1f - fin), MathHelper.Lerp(104f * k, 2f, x), 100f, 14f);
					(b2, a2, d2) = (50f * k - 76f * x, 60f * k, 90f);
					(to, pe, ba, te) = (MathHelper.Lerp(30f * k, -34f, x) * (1f - fin), (MathHelper.Lerp(10f * k, -32f, x)) * (1f - fin), 60f * x, 10f * x);
					break;
				}
				case CombatDuPatron.Dossiers:
				{
					float k = Doux(0f, 0.7f, t), w = MathF.Sin(t * 13f) * (t > 0.8f ? 1f : 0f);
					(b1, b2, e1, e2, a1, a2, d1, d2) = (150f * k + 14f * w, 150f * k - 14f * w, 26f - 70f * k, 26f - 70f * k, 10f + 12f * w, 10f - 12f * w, -4f, -4f);
					(te, pe) = (16f, -6f * k);
					break;
				}
				case CombatDuPatron.Chapeau:
				{
					float u = t % 2.7f, k = Doux(0f, 0.5f, u), x = Doux(0.66f, 0.8f, u), r = Doux(1.9f, 2.3f, u), fin = Doux(2.35f, 2.6f, u);
					(b1, a1, d1) = (MathHelper.Lerp(MathHelper.Lerp(150f * k, 74f, x), 150f, r) * (1f - fin), MathHelper.Lerp(MathHelper.Lerp(50f * k, 0f, x), 50f, r), MathHelper.Lerp(60f, 0f, x));
					(to, pe) = (MathHelper.Lerp(20f * k, -24f, x) * (1f - r), MathHelper.Lerp(6f * k, -8f, x) * (1f - r));
					break;
				}
				case CombatDuPatron.OpenSpace:
				{
					float k = Doux(0f, 0.8f, t) * (1f - Doux(5f, 5.4f, t));
					(b1, b2, e1, e2, a1, a2, d1, d2) = (0f, 0f, 88f * k + 10f, 88f * k + 10f, 0f, 0f, -6f, -6f);
					ba = 34f * k;
					break;
				}
				case CombatDuPatron.Stagiaires: // il claque des doigts et les envoie travailler
				{
					float k = Doux(0f, 0.5f, t), q = t > 0.7f ? MathF.Max(0f, 1f - (t - 0.7f) % 0.35f * 6f) : 0f;
					(b1, a1, d1, e1) = (96f * k + 12f * q, 8f + 14f * q, 70f - 60f * q, 4f);
					(b2, a2, d2, e2) = (34f * k, 104f * k, 80f, 24f);
					break;
				}
				case CombatDuPatron.Deadline:
				{
					float k = Doux(0f, 0.5f, t), q = t > 0.7f ? MathF.Max(0f, 1f - (t - 0.7f) % 1.05f * 2.4f) : 0f;
					(b1, b2, e1, e2, a1, a2, d1, d2) = (20f * k + 72f * q, 20f * k + 72f * q, 84f * k * (1f - q), 84f * k * (1f - q), 16f + 20f * q, 16f + 20f * q, 95f * q, 95f * q);
					break;
				}
				case CombatDuPatron.Mains: // il abat ses vraies mains en même temps que les géantes
				{
					var (pas, nb) = PatronPieges.Rythme(_phase);
					int n = (int)MathF.Floor((t - 0.5f) / pas);
					float u = Math.Clamp((t - 0.5f - n * pas) / pas, 0f, 1f), leve = Doux(0f, 0.35f, u), tombe = Doux(PatronPieges.Impact - 0.1f, PatronPieges.Impact, u), fin = Doux(0.86f, 1f, u);
					if (n < 0 || n >= nb) break;
					float b = MathHelper.Lerp(MathHelper.Lerp(8f, 165f, leve), 52f, tombe) * (1f - fin) + 8f * fin, a = MathHelper.Lerp(30f * leve, 4f, tombe), d = n % 3 == 2 ? 95f : 2f;
					if (n % 2 == 0) (b1, a1, e1, d1) = (b, a, -18f * leve, d); else (b2, a2, e2, d2) = (b, a, -18f * leve, d);
					(pe, to, te) = (10f * leve * (1f - tombe) - 18f * tombe * (1f - fin), (n % 2 == 0 ? 14f : -14f) * (leve - 2f * tombe) * (1f - fin), -8f);
					break;
				}
				case CombatDuPatron.Horloge: // ses bras font les aiguilles
				{
					float k = Doux(0f, 0.8f, t);
					(b1, e1, a1, d1) = (172f * k, -4f, 2f, 0f);
					(b2, e2, a2, d2) = (0f, 92f * k, 2f, 0f);
					(ba, te) = (26f * k, -14f);
					break;
				}
				case CombatDuPatron.SolPiege: // il dirige l'orchestre
				{
					float k = Doux(0f, 0.6f, t), w = MathF.Sin(h * 4.2f);
					(b1, b2, e1, e2, a1, a2, d1, d2) = (78f * k + 26f * w, 78f * k - 26f * w, 24f, 24f, 30f - 20f * w, 30f + 20f * w, 50f, 50f);
					(pe, te, ro) = (-10f, -18f, 4f * w);
					break;
				}
				case CombatDuPatron.Vire: // le doigt tendu : dehors
				{
					float k = Doux(0f, 0.35f, t), q = t < 1.2f ? MathF.Max(0f, MathF.Sin(t * 16f)) * 10f : 0f;
					(b1, a1, d1, e1) = (94f * k + q, 2f, 46f, 0f);
					(b2, a2, d2, e2) = (-14f * k, 62f * k, 60f, 44f * k);
					(to, pe, te) = (-16f * k, -9f * k, 4f);
					break;
				}
				case CombatDuPatron.Pause: // il boit son café, l'air de rien
				{
					float k = Doux(0f, 0.5f, t) * (1f - Doux(3.9f, 4.3f, t)), boit = Doux(0.9f, 1.3f, t) * (1f - Doux(1.9f, 2.2f, t)) + Doux(2.7f, 3f, t) * (1f - Doux(3.5f, 3.8f, t));
					(b2, a2, d2, e2) = (36f * k + 26f * boit, 84f * k + 40f * boit, 70f, -6f * k);
					(b1, a1, d1, e1) = (-20f * k, 40f * k, 40f, 20f);
					(te, pe, ba) = (16f * boit, 7f * k, 4f);
					break;
				}
				case CombatDuPatron.Final: // les bras au ciel, tout tourne autour de lui
				{
					float k = Doux(0f, 1.2f, t), w = MathF.Sin(h * (3f + t * 0.16f));
					(b1, b2, e1, e2, a1, a2, d1, d2) = (136f * k + 14f * w, 136f * k - 14f * w, -46f * k, -46f * k, 12f, 12f, -6f, -6f);
					(te, pe, ba, ro) = (24f * k, 8f * k, 44f * k, 5f * w);
					break;
				}
				case CombatDuPatron.EnDeux: // il aplatit le monde entre ses mains
				{
					float k = Doux(0f, 0.5f, t), x = Doux(0.95f, 1.1f, t);
					(b1, b2, e1, e2, a1, a2, d1, d2) = (MathHelper.Lerp(40f * k, 92f, x), MathHelper.Lerp(40f * k, 92f, x), 92f * k * (1f - x), 92f * k * (1f - x), 10f + 30f * x, 10f + 30f * x, -6f, -6f);
					(pe, te, ba) = (12f * k - 26f * x, 20f * k - 16f * x, 30f * k);
					break;
				}
				case CombatDuPatron.Agonie: // à genoux, les bras ballants
				{
					float k = Doux(0f, 0.8f, t), w = MathF.Sin(h * 2.2f), x = MathF.Sin(h * 19f) * MathF.Max(0f, MathF.Sin(h * 3.1f));
					(b1, b2, e1, e2, a1, a2, d1, d2) = (26f * k + 3f * w, 18f * k - 3f * w, 8f, 8f, 14f, 10f, 24f, 24f);
					(pe, te, ro, ba) = (-27f * k + 2f * w + 2f * x, -20f * k - 3f * w, 5f * k + 2f * x, 12f);
					break;
				}
				case CombatDuPatron.Bug:
					(b1, b2, e1, e2, a1, a2, pe, ro, te) = (30f * MathF.Sin(h * 31f), 30f * MathF.Sin(h * 27f + 1f), 40f, 40f, 40f, 40f, 8f * MathF.Sin(h * 43f), 9f * MathF.Sin(h * 37f), 14f * MathF.Sin(h * 29f));
					break;
			}
			return new[] { b1, e1, a1, d1, b2, e2, a2, d2, pe, to, ro, te, ba };
		}

		private static Matrix Tourne(float x, float y, float z) => Matrix.CreateRotationZ(MathHelper.ToRadians(z)) * Matrix.CreateRotationX(MathHelper.ToRadians(x)) * Matrix.CreateRotationY(MathHelper.ToRadians(y));

		// La place de chaque pièce, dans les mesures du modèle.
		internal static Matrix Os(string nom, float[] p, float h)
		{
			string n = nom;
			int i = n[^1] - '0';
			bool un = i == 1;
			float s = un ? 1f : -1f; // le bras 1 est du côté Z positif
			if (i is 1 or 2) n = n[..^1];
			return n switch
			{
				"corps" => Tourne(p[10], 0f, p[8]),
				"tete" => Tourne(-p[10] * 0.6f, 0f, p[11] + 2f * MathF.Sin(h * 1.3f) - p[8] * 0.5f),
				"chapeau" => Tourne(7f + 1.5f * MathF.Sin(h * 2.1f), 0f, 2f * MathF.Sin(h * 1.7f) - p[8] * 0.15f), // un peu de travers, comme sur le logo
				"basque" => Tourne(s * -3f, 0f, -p[12] + 4f * MathF.Sin(h * 2.3f + i)),
				"bras" => Tourne(-s * p[un ? 1 : 5], 0f, p[un ? 0 : 4]),
				"avbras" => Tourne(0f, 0f, p[un ? 2 : 6]),
				"main" => Tourne(0f, 0f, 3f * MathF.Sin(h * 2f + i)),
				"doigts" => Tourne(0f, 0f, p[un ? 3 : 7]),
				"pouce" => Tourne(s * 0.45f * MathF.Max(0f, p[un ? 3 : 7]), 0f, 0.3f * p[un ? 3 : 7]),
				_ => Matrix.Identity
			};
		}

		internal static Matrix[] Placer(string[] noms, Vector3[] pivots, int[] parents, float[] p, float h, Matrix monde)
		{
			var places = new Matrix[noms.Length];
			for (int i = 0; i < places.Length; i++)
			{
				Matrix l = noms[i].StartsWith("neon") ? Matrix.Identity : Matrix.CreateTranslation(-pivots[i]) * Os(noms[i], p, h) * Matrix.CreateTranslation(pivots[i]);
				places[i] = l * (parents[i] >= 0 ? places[parents[i]] : monde);
			}
			return places;
		}

		private static Matrix _tasse;
		private static Vector3 _oeilTasse;
		private static object _mug;
		// Une tasse blanche, un café noir, et un bord rose.
		internal static List<Grappins.Quad> Tasse()
		{
			var f = new List<Grappins.Quad>();
			Grappins.Cube(f, Vector3.Zero, new Vector3(4.2f, 5f, 4.2f), 0.125f); Grappins.Cube(f, new Vector3(0f, 4.9f, 0f), new Vector3(3.4f, 0.3f, 3.4f), 0.375f); Grappins.Cube(f, new Vector3(0f, 1f, 0f), new Vector3(4.4f, 1f, 4.4f), 0.625f);
			Grappins.Cube(f, new Vector3(6f, 0f, 0f), new Vector3(2f, 3f, 0.9f), 0.125f); Grappins.Cube(f, new Vector3(5.4f, 0f, 0f), new Vector3(1f, 1.6f, 1f), 0.875f);
			return f;
		}

		public static int Coup => _coup;
		public static float Heure => _t;
		public static float Cap => _cap;
		public static Vector3 Tombe { get; private set; }
		private static int _phase;
		private static float _taille = 1f, _mort = -1f;
		public static bool Meurt => _mort is >= 0f and < 14f;

		// L'attaque en cours, à l'heure exacte : le serveur la donne par à-coups, on la laisse couler entre deux nouvelles.
		public static void Suivre(Mob b)
		{
			double q = _montre.Elapsed.TotalSeconds;
			float dt = (float)Math.Clamp(q - _quand, 0.0, 0.1), h = (float)(q % 3600.0);
			if (dt < 0.001f) return;
			_quand = q;
			int coup = (int)CombatDuPatron.Etape.GetValue(b);
			_phase = Math.Clamp(b.Phase, 0, 2);
			float t = (float)CombatDuPatron.Temps.GetValue(b), vite = coup is CombatDuPatron.Arrive or CombatDuPatron.Final or CombatDuPatron.Agonie or CombatDuPatron.Horloge or CombatDuPatron.Mains or CombatDuPatron.SolPiege or CombatDuPatron.Vire or CombatDuPatron.Pause or CombatDuPatron.EnDeux ? 1f : 1f + 0.14f * _phase;
			if (!_vu || coup != _coup || Math.Abs(t - _t) > 0.3f) { if (coup != _coup) Bruit(coup); (_coup, _t) = (coup, t); } else _t += dt * vite + (t - _t) * 0.12f;
			float[] but = Viser(_coup, _t, h);
			for (int i = 0; i < but.Length; i++) _p[i] = _vu ? _p[i] + (but[i] - _p[i]) * (1f - MathF.Exp(-dt * (_coup is CombatDuPatron.Poing or CombatDuPatron.Mains ? 26f : 13f))) : but[i];
			_toupie = _coup == CombatDuPatron.OpenSpace ? _toupie + dt * 5.4f * Doux(0.2f, 1.1f, _t) : _coup is CombatDuPatron.Horloge or CombatDuPatron.Final ? _toupie + dt * 0.9f : _toupie * MathF.Exp(-dt * 6f);
			if (_coup is not (CombatDuPatron.OpenSpace or CombatDuPatron.Horloge or CombatDuPatron.Final)) _toupie = MathHelper.WrapAngle(_toupie);
			_cap = _vu ? _cap + MathHelper.WrapAngle(b.Heading - _cap) * (1f - MathF.Exp(-dt * 9f)) : b.Heading;
			_taille += ((_phase == 2 && _coup != CombatDuPatron.Agonie ? 1.22f : 1f) - _taille) * (1f - MathF.Exp(-dt * 1.6f)); // en burn-out, il gonfle
			float u = _t % 2.7f;
			_sansChapeau = _coup == CombatDuPatron.Chapeau && u is > 0.75f and < 2.33f;
			Tombe = b.Position;
			_vu = true;
		}

		public static void Mourir(float t = 0f) => _mort = t;

		// Sa chute : il tremble, ses pièces s'envolent en pixels, et son chapeau redescend tout doucement.
		private static void Chute(Vector3 oeil, Action<object, int, Matrix, Vector3> dessin)
		{
			double q = _montre.Elapsed.TotalSeconds;
			_mort += (float)Math.Clamp(q - _quand, 0.0, 0.1);
			_quand = q;
			if (Sculptures.Piece3D(10) is not { } m) return;
			float h = (float)(q % 3600.0), t = _mort, eclate = t - 3.6f, cap = _cap + MathHelper.ToRadians(_p[9]);
			float[] but = Viser(CombatDuPatron.Agonie, 3f + t, h);
			for (int i = 0; i < but.Length; i++) _p[i] += (but[i] - _p[i]) * 0.1f;
			var av = new Vector3(MathF.Sin(cap), 0f, -MathF.Cos(cap));
			Vector3 co = Vector3.Cross(av, Vector3.Up), ou = Tombe - oeil + Vector3.Down * 1.1f;
			if (eclate < 0f) ou += new Vector3(MathF.Sin(h * 61f), 0f, MathF.Cos(h * 57f)) * 0.03f * (1f + t * 2.4f);
			Matrix monde = Matrix.CreateScale(m.Echelle / 16f) * new Matrix(av.X, av.Y, av.Z, 0, 0, 1, 0, 0, co.X, co.Y, co.Z, 0, ou.X, ou.Y, ou.Z, 1);
			Matrix[] places = Placer(m.Noms, m.Pivots, m.Parents, _p, h, monde);
			for (int o = 0; o < m.Tranches.Length; o++)
			{
				int k = m.Tranches[o];
				if (k < 0) continue;
				string n = m.Noms[k];
				if (n.EndsWith("chapeau")) { if (eclate < 0f) dessin(m.Corps, o, places[k], n.StartsWith("neon") ? Vector3.One : new Vector3(0.9f)); continue; }
				Matrix p = places[k];
				if (eclate >= 0f)
				{
					float vie = 1f - eclate / 2.6f;
					if (vie <= 0f) continue;
					Vector3 piv = Vector3.Transform(m.Pivots[k], p), v = new(MathF.Sin(k * 2.4f) * 7f, 9f + k * 37 % 7, MathF.Cos(k * 2.4f) * 7f);
					p = p * Matrix.CreateTranslation(-piv) * Matrix.CreateScale(vie) * Matrix.CreateRotationX(eclate * (2f + k % 3)) * Matrix.CreateRotationZ(eclate * (1.5f + k % 4)) * Matrix.CreateTranslation(piv + v * eclate + Vector3.Down * 6f * eclate * eclate);
				}
				bool neon = n.StartsWith("neon");
				dessin(m.Corps, o, p, neon ? Vector3.One * (MathF.Sin(h * (20f + t * 14f) + k) > -0.2f ? 1.6f : 0.15f) : new Vector3(0.8f));
			}
			for (int i = 0; i < 90 && eclate >= 0f; i++) // les pixels montent vers le ciel
			{
				float r = i * 0.7548f % 1f, a = i * 2.4f, e = eclate - i * 0.5698f % 1f * 2.2f;
				if (e < 0f || e > 6f) continue;
				Vector3 d = ou + new Vector3(MathF.Cos(a + e * 0.6f) * (1f + 5f * r + e), 1f + e * (3f + 5f * r), MathF.Sin(a + e * 0.6f) * (1f + 5f * r + e));
				dessin(i % 2 == 0 ? _cyan : _rose, 0, Matrix.CreateScale(0.9f * (1f - e / 6f)) * Matrix.CreateRotationX(e * 3f + i) * Matrix.CreateRotationY(e * 2f) * Matrix.CreateTranslation(d), Vector3.One);
			}
			if (eclate >= 0f)
			{
				float y = Math.Max(0.35f, 9.5f - eclate * 1.35f);
				ChapeauEnVol(Tombe - oeil + new Vector3(MathF.Sin(eclate * 1.5f) * 1.3f * (y > 0.4f ? 1f : 0f), y, 0f), eclate < 7f ? eclate * 1.1f : 7.7f, 0.22f * MathF.Sin(eclate * 1.9f) * (y > 0.4f ? 1f : 0f), dessin);
			}
		}

		// Renvoie faux si on ne trouve pas le boss : le dessin ordinaire prend alors le relais.
		internal static bool Dessiner(Sculptures.Sculpture m, Vector3 ici, Vector3 oeil, Vector3 couleur, float opacite, Action<int, Matrix, Vector3, float> dessin)
		{
			Mob b = CombatDuPatron.LePatron();
			if (b == null || Vector3.DistanceSquared(b.Position, ici) > 900f) return false;
			Suivre(b);
			float h = (float)(_montre.Elapsed.TotalSeconds % 3600.0);
			bool bug = _coup == CombatDuPatron.Bug;
			float cap = _cap + _toupie + MathHelper.ToRadians(_p[9]);
			var av = new Vector3(MathF.Sin(cap), 0f, -MathF.Cos(cap));
			Vector3 co = Vector3.Cross(av, Vector3.Up), ou = b.Position - oeil + Vector3.Up * (_coup == CombatDuPatron.Agonie ? -1.1f * Doux(0f, 0.6f, _t) : _coup == CombatDuPatron.Arrive && _t < 6.5f ? -1f * Doux(5.2f, 5.32f, _t) * (1f - Doux(6f, 6.5f, _t)) : 0.28f * MathF.Sin(h * 1.9f));
			if (bug) ou += new Vector3(MathF.Sin(h * 71f), MathF.Sin(h * 53f) * 0.5f, MathF.Cos(h * 67f)) * 0.22f;
			Matrix monde = Matrix.CreateScale(m.Echelle / 16f * _taille) * new Matrix(av.X, av.Y, av.Z, 0, 0, 1, 0, 0, co.X, co.Y, co.Z, 0, ou.X, ou.Y, ou.Z, 1);
			Matrix[] places = Placer(m.Noms, m.Pivots, m.Parents, _p, h, monde);
			// Avant un coup de poing, ses néons clignotent.
			bool alerte = _coup == CombatDuPatron.Agonie && MathF.Sin(h * 3.1f) > 0f || _coup == CombatDuPatron.Poing && _t is > 0.35f and < 1f || _coup == CombatDuPatron.Colere && _t < 1.5f;
			float eclat = alerte ? (MathF.Sin(h * 42f) > 0f ? 2.2f : 0.55f) : 0.9f + 0.12f * MathF.Sin(h * 2.7f);
			for (int o = 0; o < m.Tranches.Length; o++)
			{
				int k = m.Tranches[o];
				string n = k < 0 ? "" : m.Noms[k];
				if (_sansChapeau && n.EndsWith("chapeau")) continue;
				if (bug && MathF.Sin(h * 90f + o * 1.9f) > 0.72f) continue; // des morceaux sautent, comme une image qui bugue
				if (n == "main2") (_tasse, _oeilTasse) = (places[k], oeil);
				dessin(o, k < 0 ? monde : places[k], n.StartsWith("neon") ? Vector3.One * eclat : Vector3.Max(couleur, new Vector3(0.42f)), 1f);
			}
			return true;
		}

		private static void Bruit(int coup)
		{
			var s = coup switch
			{
				CombatDuPatron.Colere or CombatDuPatron.Final => Terraria.ID.SoundID.Roar, CombatDuPatron.Poing => Terraria.ID.SoundID.Item15, CombatDuPatron.Chapeau => Terraria.ID.SoundID.Item7,
				CombatDuPatron.Bug => Terraria.ID.SoundID.Item94, CombatDuPatron.Deadline => Terraria.ID.SoundID.Item29, CombatDuPatron.OpenSpace => Terraria.ID.SoundID.Item117, CombatDuPatron.Stagiaires => Terraria.ID.SoundID.Item44, CombatDuPatron.Mains or CombatDuPatron.Horloge or CombatDuPatron.Pause or CombatDuPatron.Agonie => Terraria.ID.SoundID.Item37, _ => Terraria.ID.SoundID.Item12
			};
			Terraria.Audio.SoundEngine.PlaySound(s);
		}
	}
}
