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
			Protection.Brancher(typeof(ThingModels), "Make", (OrigFaire orig, int tile, Color[] image, int l, int h, int cl, int ch, ObjectRest pose, bool penche) =>
			{
				if (!Faits.TryGetValue(tile, out BoxModel m))
					return orig(tile, image, l, h, cl, ch, pose, penche);
				Remplaces++;
				return m;
			}, typeof(int), typeof(Color[]), typeof(int), typeof(int), typeof(int), typeof(int), typeof(ObjectRest), typeof(bool));
			Protection.Brancher(typeof(ObjectItems), "Describe", (OrigDecrire2 orig, int tile, int style, string cle, int objet, bool autre) => Gonfler(orig(tile, style, cle, objet, autre)),
				typeof(int), typeof(int), typeof(string), typeof(int), typeof(bool));
			Protection.Brancher(typeof(ObjectItems), "DescribePlainly", (OrigDecrire orig, int tile, int style, string cle, int objet) => Gonfler(orig(tile, style, cle, objet)),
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
				Array.Copy(ObjectSheet.Shared.Pixels, k.SpriteX + (k.SpriteY + y) * ObjectSheet.Size, image, y * k.SpriteWide, k.SpriteWide);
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
