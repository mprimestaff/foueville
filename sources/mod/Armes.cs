using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Physics;
using TerraVoxel.Rendering;

namespace Foueville
{
	// Ce que tirent les armes du Patron : de vraies agrafes, le tampon « REFUSÉ », et son chapeau.
	public abstract class TirDuButin : ModProjectile
	{
		public override string Texture => "Foueville/Images/PatronTir";
		public override void SetDefaults() => (Projectile.width, Projectile.height, Projectile.friendly, Projectile.tileCollide, Projectile.timeLeft, Projectile.aiStyle, Projectile.penetrate) = (10, 10, true, true, 180, -1, 1);
	}
	public class TirAgrafe : TirDuButin { public override void SetDefaults() { base.SetDefaults(); (Projectile.DamageType, Projectile.penetrate, Projectile.ArmorPenetration) = (DamageClass.Ranged, 2, 15); } }
	public class TirTampon : TirDuButin { public override void SetDefaults() { base.SetDefaults(); Projectile.DamageType = DamageClass.Magic; } }
	public class TirChapeau : TirDuButin { public override void SetDefaults() { base.SetDefaults(); (Projectile.DamageType, Projectile.penetrate) = (DamageClass.Melee, 3); } }

	// Les modèles en relief de ces armes, dans la main, au sol et sur les autres joueurs. Ils viennent de Modeles/armes.txt.
	public class Armes : ModSystem
	{
		private delegate HeldMesh OrigForme(int objet, Color[] px, int l, int h, int max, bool sol);
		private delegate ShotKind OrigTir(int type, Item objet);
		private static readonly Dictionary<string, List<float[]>> _blocs = new();
		private static object _agrafe, _tampon, _anneau;
		private static int _a, _t, _c;

		public override void Load()
		{
			Protection.Brancher(typeof(WeaponBridge), "Describe", (Func<OrigTir, int, Item, ShotKind>)((orig, type, objet) =>
			{
				if (type < Terraria.ID.ProjectileID.Count) return orig(type, objet);
				if (type == ModContent.ProjectileType<TirTampon>()) { ShotKind k = orig(634, objet); (k.Id, k.Radius) = (type, 0.55f); return k; }
				if (type == ModContent.ProjectileType<TirChapeau>()) { ShotKind k = orig(635, objet); (k.Id, k.Radius, k.Pierce, k.HitsBlocks, k.Life, k.Blast) = (type, 0.8f, 3, false, 1.8f, 0f); return k; }
				return orig(type, objet);
			}), typeof(int), typeof(Item));
			if (Main.dedServ) return;
			Lire();
			Protection.Brancher(typeof(ItemKinds), "Build", (Func<OrigForme, int, Color[], int, int, int, bool, HeldMesh>)((orig, objet, px, l, h, max, sol) =>
			{
				HeldMesh m = orig(objet, px, l, h, max, sol);
				if (objet >= Terraria.ID.ItemID.Count && ItemLoader.GetItem(objet) is ObjetDuPatron o && _blocs.TryGetValue(o.Name, out var b)) Tailler(m, b, Math.Max(l, h));
				return m;
			}), typeof(int), typeof(Color[]), typeof(int), typeof(int), typeof(int), typeof(bool));
		}

		public override void Unload() { _blocs.Clear(); Vider(); }
		public static void Vider() => (_agrafe, _tampon, _anneau) = (null, null, null);

		private void Lire()
		{
			List<float[]> l = null;
			foreach (string s in System.Text.Encoding.UTF8.GetString(Mod.GetFileBytes("Modeles/armes.txt")).Split('\n'))
			{
				string[] m = s.Trim().Split(' ');
				if (m.Length < 4) continue;
				if (m[0] == "#") { _blocs[m[1]] = l = new(); continue; }
				l.Add(m.Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray());
			}
		}

		// Remplace les faces de l'image épaissie par celles du modèle. La prise en main reste celle du jeu.
		private static void Tailler(HeldMesh m, List<float[]> blocs, int cote)
		{
			float e = HeldItemPose.PixelSize(cote);
			var c = new List<Vector3>(); var t = new List<Color>();
			foreach (float[] b in blocs)
			{
				float a = MathHelper.ToRadians(b[9]), co = MathF.Cos(a), si = MathF.Sin(a);
				Vector3 P(int i) { float x = b[(i & 1) == 0 ? 0 : 3] - b[10], y = b[(i & 2) == 0 ? 1 : 4] - b[11]; return new Vector3(b[10] + x * co - y * si, b[11] + x * si + y * co, b[(i & 4) == 0 ? 2 : 5]) * e; }
				void F(int p, int q, int r, int s, float o) { c.Add(P(p)); c.Add(P(q)); c.Add(P(r)); c.Add(P(s)); t.Add(new Color((int)(b[6] * o), (int)(b[7] * o), (int)(b[8] * o))); }
				F(4, 6, 7, 5, 1f); F(1, 3, 2, 0, 0.94f); F(0, 2, 6, 4, 0.74f); F(5, 7, 3, 1, 0.82f); F(6, 2, 3, 7, 0.9f); F(0, 4, 5, 1, 0.58f);
			}
			(m.Corners, m.Colours, m.Quads) = (c.ToArray(), t.ToArray(), t.Count);
		}

		// ---- En vol ----

		private static readonly Color Cyan = new(55, 213, 252), Rose = new(236, 68, 255), Blanc = new(246, 248, 255), Acier = new(176, 188, 214), Bleu = new(30, 34, 62);

		private static List<Grappins.Quad> Agrafe()
		{
			var f = new List<Grappins.Quad>();
			void C(float x, float y, float z, float a, float b, float d, int c) => Grappins.Cube(f, new Vector3(x, y, z), new Vector3(a, b, d), (c + 0.5f) / 3f);
			C(0f, 0f, -0.2f, 0.26f, 0.05f, 0.05f, 0);
			foreach (int s in new[] { -1, 1 }) { C(s * 0.22f, 0f, 0.06f, 0.045f, 0.05f, 0.24f, 0); C(s * 0.22f, 0f, 0.33f, 0.03f, 0.03f, 0.06f, 1); C(s * 0.22f, 0f, -0.75f, 0.014f, 0.014f, 0.5f, 2); }
			return f;
		}

		// Le cachet : un cadre, et REFUSÉ en relief, lisible de celui qui tire comme de celui qui le reçoit.
		private static readonly string[] Mot = { "....................#...", "###.###.###.#.#.###.###.", "#.#.#...#...#.#.#...#...", "##..##..##..#.#.###.##..", "#.#.#...#...#.#...#.#...", "#.#.###.#...###.###.###." };
		private static List<Grappins.Quad> Cachet()
		{
			var f = new List<Grappins.Quad>();
			void C(float x, float y, float z, float a, float b, float d, int c) => Grappins.Cube(f, new Vector3(x, y, z), new Vector3(a, b, d), (c + 0.5f) / 3f);
			const float p = 0.05f;
			foreach (int s in new[] { -1, 1 }) { C(0f, s * 0.31f, 0f, 0.74f, 0.045f, 0.05f, 0); C(s * 0.70f, 0f, 0f, 0.045f, 0.31f, 0.05f, 0); C(0f, s * 0.24f, 0f, 0.64f, 0.015f, 0.035f, 1); }
			C(0f, 0f, 0f, 0.66f, 0.27f, 0.012f, 2);
			for (int y = 0; y < Mot.Length; y++)
				for (int x = 0; x < Mot[y].Length; x++)
					if (Mot[y][x] == '#') foreach (int s in new[] { -1, 1 }) C(s * (11f - x) * p, (2.9f - y) * p, s * 0.035f, p * 0.5f, p * 0.5f, 0.03f, 1);
			return f;
		}

		// Vrai si c'est un de nos tirs, et qu'il est dessiné.
		internal static bool Peindre(object soi, in Shot s, int id, Vector3 ou, float fin)
		{
			if (_a == 0) (_a, _t, _c) = (ModContent.ProjectileType<TirAgrafe>(), ModContent.ProjectileType<TirTampon>(), ModContent.ProjectileType<TirChapeau>());
			if (id != _a && id != _t && id != _c) return false;
			if (Toupies._dessiner == null || ou.LengthSquared() > fin * fin) return true;
			_agrafe ??= Vie.Corps(Agrafe(), 1.6f, Acier, Blanc, Cyan);
			_tampon ??= Vie.Corps(Cachet(), 1f, Rose, new Color(255, 214, 255), new Color(96, 20, 110));
			_anneau ??= Vie.Corps(PatronDessin.Cercle(), 2f, Cyan, Rose);
			float a = s.Age, nait = Math.Clamp(a * 10f, 0.25f, 1f);
			Vector3 v = s.Velocity.LengthSquared() > 0.01f ? Vector3.Normalize(s.Velocity) : Vector3.UnitZ, x = Vector3.Cross(Vector3.Up, v);
			x = x.LengthSquared() > 1e-4f ? Vector3.Normalize(x) : Vector3.UnitX;
			Vector3 y = Vector3.Cross(v, x);
			var cap = new Matrix(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, v.X, v.Y, v.Z, 0, 0, 0, 0, 1);
			void D(object c, int i, Matrix m, Vector3 l) => Toupies._dessiner.Invoke(soi, new[] { c, i, m, l, (object)1f });
			if (id == _a) D(_agrafe, 0, Matrix.CreateScale(1.15f) * Matrix.CreateRotationZ(s.Serial * 1.3f) * cap * Matrix.CreateTranslation(ou), Vector3.One);
			else if (id == _t) D(_tampon, 0, Matrix.CreateScale((0.9f + 0.25f * MathF.Max(0f, 1f - a * 3f)) * nait) * Matrix.CreateRotationZ(0.22f * MathF.Sin(a * 9f + s.Serial)) * cap * Matrix.CreateTranslation(ou), Vector3.One);
			else
			{
				PatronDessin.ChapeauEnVol(ou, a * 20f, 0.3f, D, 0.34f * nait);
				D(_anneau, 0, Matrix.CreateScale(1.25f * nait, 2f, 1.25f * nait) * Matrix.CreateRotationY(-a * 9f) * Matrix.CreateRotationX(0.3f) * Matrix.CreateTranslation(ou), Vector3.One);
			}
			return true;
		}
	}
}
