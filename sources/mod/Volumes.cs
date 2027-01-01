using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Rendering;
using TerraVoxel.World;

namespace Foueville
{
	// Objets posés dans le monde : nos propres modèles quand celui d'origine n'est qu'un dessin épaissi,
	// et un vrai volume pour les petites choses que le jeu laisse en deux images croisées (cailloux, stalactites, gemmes, cristaux).
	public class Volumes : ModSystem
	{
		private delegate BoxModel OrigFaire(int tile, Color[] image, int l, int h, int cl, int ch, ObjectRest pose, bool penche);
		private delegate ObjectKind OrigDecrire(int tile, int style, string cle, int objet);
		private delegate ObjectKind OrigDecrire2(int tile, int style, string cle, int objet, bool autre);
		private delegate bool OrigGemme(ObjectKind g, int rang);

		private static readonly Dictionary<int, BoxModel> Faits = new();
		private static readonly System.Reflection.MethodInfo Habille = Jeu.Methode(typeof(ThingModels), "Wear", typeof(ObjectKind), typeof(BoxModel));
		public static int Remplaces, Gonfles;

		public override void Load()
		{
			if (Main.dedServ)
				return;
			Lire(Mod.GetFileBytes("Modeles/meubles.bin"));
			if (Mod.FileExists("Modeles/sculptes.bin")) LireSculptes(Mod.GetFileBytes("Modeles/sculptes.bin"));
			Protection.Brancher(typeof(ThingModels), "Make", (OrigFaire orig, int tile, Color[] image, int l, int h, int cl, int ch, ObjectRest pose, bool penche) =>
			{
				if (!Faits.TryGetValue(tile, out BoxModel m))
					return orig(tile, image, l, h, cl, ch, pose, penche);
				Remplaces++;
				return m;
			}, typeof(int), typeof(Color[]), typeof(int), typeof(int), typeof(int), typeof(int), typeof(ObjectRest), typeof(bool));
			Protection.Brancher(typeof(ObjectItems), "Describe", (OrigDecrire2 orig, int tile, int style, string cle, int objet, bool autre) => Gonfler(Sculpter(Gonfler(orig(tile, style, cle, objet, autre)), tile, style)),
				typeof(int), typeof(int), typeof(string), typeof(int), typeof(bool));
			Protection.Brancher(typeof(ObjectItems), "DescribePlainly", (OrigDecrire orig, int tile, int style, string cle, int objet) => Gonfler(Sculpter(Gonfler(orig(tile, style, cle, objet)), tile, style)),
				typeof(int), typeof(int), typeof(string), typeof(int));
			Protection.Brancher(typeof(ObjectItems), "GemPicture", (OrigGemme orig, ObjectKind g, int rang) =>
			{
				bool ok = orig(g, rang);
				if (ok)
				{
					g.Model = null;
					Gonfler(g, rang >= 3);
				}
				return ok;
			}, typeof(ObjectKind), typeof(int));
		}

		// --- Les meubles sculptés, un par sorte et par matière.
		private static byte[] _sculptes;
		private static readonly Dictionary<(int, int), int> _place = new();
		private static readonly Dictionary<int, BoxModel> _montes = new();
		private static readonly System.Reflection.FieldInfo _images = typeof(ObjectAnim).GetField("_frames", Jeu.Tout);
		public static int Sculptes;

		private static void LireSculptes(byte[] f)
		{
			_sculptes = f;
			using var r = new BinaryReader(new MemoryStream(f));
			for (int n = r.ReadInt32(); n > 0; n--) { int t = r.ReadInt16(), s = r.ReadInt16(); _place[(t, s)] = r.ReadInt32(); }
		}

		private static BoxModel Monter(int ou)
		{
			if (_montes.TryGetValue(ou, out BoxModel m)) return m;
			using var r = new BinaryReader(new MemoryStream(_sculptes));
			r.BaseStream.Position = ou;
			int l = r.ReadUInt16(), h = r.ReadUInt16();
			var pal = new Color[r.ReadUInt16()];
			for (int i = 0; i < pal.Length; i++) pal[i] = new Color(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte());
			var image = new Color[l * h];
			for (int i = 0; i < image.Length; i++) image[i] = pal[pal.Length > 256 ? r.ReadUInt16() : r.ReadByte()];
			var faces = new ModelFace[r.ReadUInt16()];
			Vector3 min = new(9999f), max = new(-9999f);
			Span<Vector3> p = stackalloc Vector3[4]; Span<Vector2> u = stackalloc Vector2[4];
			for (int i = 0; i < faces.Length; i++)
			{
				int sens = r.ReadByte();
				for (int k = 0; k < 4; k++) { p[k] = new Vector3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()); min = Vector3.Min(min, p[k]); max = Vector3.Max(max, p[k]); }
				int x0 = r.ReadByte(), y0 = r.ReadByte(), x1 = r.ReadByte() + 1, y1 = r.ReadByte() + 1, tour = r.ReadByte();
				for (int k = 0; k < 4; k++) { int c = tour >> k * 2 & 3; u[k] = new Vector2((c & 1) != 0 ? x1 - 0.03f : x0 + 0.03f, (c & 2) != 0 ? y1 - 0.03f : y0 + 0.03f); }
				faces[i] = new ModelFace
				{
					A = p[0], B = p[1], C = p[2], D = p[3], UvA = u[0], UvB = u[1], UvC = u[2], UvD = u[3],
					Normal = sens switch { 0 => Vector3.UnitX, 1 => -Vector3.UnitX, 2 => Vector3.UnitY, 3 => -Vector3.UnitY, 4 => Vector3.UnitZ, _ => -Vector3.UnitZ }
				};
			}
			return _montes[ou] = new BoxModel { Name = "foueville " + ou, Picture = image, PictureWide = l, PictureTall = h, Faces = faces, Min = min, Max = max };
		}

		private static ObjectKind Sculpter(ObjectKind k, int tile, int style)
		{
			if (k == null || !_place.TryGetValue((tile, style), out int ou)) return k;
			try
			{
				BoxModel m = Monter(ou);
				var avant = new List<Rectangle> { new(k.SpriteX, k.SpriteY, k.SpriteWide, k.SpriteTall) };
				if (k.Anim != null && _images.GetValue(k.Anim) is List<ObjectAnimFrame> im)
					foreach (ObjectAnimFrame a in im) if (a.AtlasX != k.SpriteX || a.AtlasY != k.SpriteY) avant.Add(new Rectangle(a.AtlasX, a.AtlasY, k.Anim.Wide, k.Anim.Tall));
				if (!(bool)Habille.Invoke(null, new object[] { k, m })) return k;
				k.Anim = null;
				Sculptes++;
				foreach (Rectangle a in avant) RangePlanche.Rendre(a.X, a.Y, a.Width, a.Height);
			}
			catch (Exception e) { Foueville.Moi.Logger.Warn($"Meuble {tile}:{style} : {(e.InnerException ?? e).Message}"); }
			return k;
		}

		private static ObjectKind Gonfler(ObjectKind k) => k == null ? null : Gonfler(k, k.OnCeiling && !k.OnFloor);

		private static ObjectKind Gonfler(ObjectKind k, bool plafond)
		{
			if (k.Model != null && Faits.TryGetValue(k.Tile, out BoxModel notre) && k.Model == notre)
			{
				Habille.Invoke(null, new object[] { k, notre }); // range l'image du modèle avec celles du jeu
				return k;
			}
			if (!k.Crossed || k.Model != null || k.Tile is not (165 or 185 or 178 or 129) || k.SpriteWide <= 0 || k.SpriteTall <= 0)
				return k;
			var image = new Color[k.SpriteWide * k.SpriteTall];
			for (int y = 0; y < k.SpriteTall; y++)
				Array.Copy(ObjectSheet.Shared.Pixels, k.SpriteX + (k.SpriteY + y) * RangePlanche.Cote, image, y * k.SpriteWide, k.SpriteWide);
			// 28 : tourné comme un pot, pour les pointes. 185 : gonflé comme un tas de pierres, pour le reste.
			BoxModel m = FurnitureModel.Make(k.Tile == 165 ? 28 : 185, image, k.SpriteWide, k.SpriteTall, 1, k.Tall, plafond ? ObjectRest.Ceiling : ObjectRest.Floor, ThingSets.None, "volume " + k.Key);
			if (m == null)
				return k;
			(k.Model, k.ModelScale) = (m, 0.0625f); // toujours « croisé » : le joueur ne bute pas dessus
			Gonfles++;
			return k;
		}

		private static void Lire(byte[] f)
		{
			using var r = new BinaryReader(new MemoryStream(f));
			for (int n = r.ReadInt32(); n > 0; n--)
			{
				int tile = r.ReadInt32();
				r.ReadInt32();
				int l = r.ReadInt32(), h = r.ReadInt32();
				var image = new Color[l * h];
				for (int i = 0; i < image.Length; i++)
					image[i] = new Color(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte());
				var faces = new ModelFace[r.ReadInt32()];
				Vector3 V() => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
				Vector2 U() => new(r.ReadSingle(), r.ReadSingle());
				Vector3 min = new(9999f), max = new(-9999f);
				for (int i = 0; i < faces.Length; i++)
				{
					ModelFace q = default;
					(q.A, q.B, q.C, q.D) = (V(), V(), V(), V());
					(q.UvA, q.UvB, q.UvC, q.UvD) = (U(), U(), U(), U());
					foreach (Vector3 p in new[] { q.A, q.B, q.C, q.D })
						(min, max) = (Vector3.Min(min, p), Vector3.Max(max, p));
					faces[i] = q;
				}
				for (int i = 0; i < faces.Length; i++)
					faces[i].Normal = V();
				Faits[tile] = new BoxModel { Name = "foueville " + tile, Picture = image, PictureWide = l, PictureTall = h, Faces = faces, Min = min, Max = max };
			}
		}
	}
}
