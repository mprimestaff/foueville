using System;
using System.Collections.Generic;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ModLoader;
using Terraria.UI;
using TerraVoxel.Core;
using TerraVoxel.Rendering;
using TerraVoxel.World;

namespace Foueville
{
	// Dans la barre, l'inventaire et les coffres, les blocs s'affichent en cube, comme dans Minecraft.
	public class Icones : ModSystem
	{
		private static readonly Dictionary<(int bloc, int taille), Texture2D> _faites = new();
		private static readonly Dictionary<int, byte> _blocs = new();
		private static MethodInfo _face;

		public override void Load()
		{
			if (Main.dedServ)
				return;
			_face = Jeu.Methode(typeof(HeldItemRenderer), "Face", typeof(Color[]), typeof(int), typeof(int));
			On_ItemSlot.DrawItemIcon += Dessiner;
		}

		public override void Unload()
		{
			if (Main.dedServ)
				return;
			Main.QueueMainThreadAction(() =>
			{
				foreach (Texture2D t in _faites.Values) t?.Dispose();
				_faites.Clear();
			});
			_blocs.Clear();
		}

		public static byte Bloc(Item o)
		{
			if (o == null || o.IsAir)
				return 0;
			if (!_blocs.TryGetValue(o.type, out byte b))
			{
				b = Main.itemAnimations[o.type] != null || o.createTile is >= 330 and <= 333 ? (byte)0 : BlockItems.BlockFor(o);
				_blocs[o.type] = b = b != 0 && Blocks.Cutout[b] == 5 ? (byte)0 : b; // les pointes ne sont pas des cubes
			}
			return b;
		}

		private static float Dessiner(On_ItemSlot.orig_DrawItemIcon orig, Item o, int contexte, SpriteBatch sb, Vector2 centre, float echelle, float limite, Color lumiere)
		{
			byte b = Jeu.Pret && Reglages.Moi.IconesEn3D ? Bloc(o) : (byte)0;
			if (b == 0)
				return orig(o, contexte, sb, centre, echelle, limite, lumiere);
			float vue = Math.Max(0.5f, Main.UIScale);
			int taille = Math.Clamp((int)MathF.Round(limite * echelle * 1.08f * vue), 12, 160);
			if (Cube(sb.GraphicsDevice, b, taille) is not { } t)
				return orig(o, contexte, sb, centre, echelle, limite, lumiere);
			sb.Draw(t, centre, null, lumiere, 0f, new Vector2(t.Width, t.Height) / 2f, 1f / vue, SpriteEffects.None, 0f);
			return 1f;
		}

		// Image faite à la taille exacte de la case, pour rester nette.
		private static Texture2D Cube(GraphicsDevice g, byte bloc, int n)
		{
			if (_faites.TryGetValue((bloc, n), out Texture2D t) && !t.IsDisposed)
				return t;
			Color[] atlas = BlockAtlas.Pixels;
			if (atlas == null)
				return null;
			if (_faites.Count > 1500)
			{
				foreach (Texture2D v in _faites.Values) v.Dispose();
				_faites.Clear();
			}
			Color[] F(int k) => (Color[])_face.Invoke(null, new object[] { atlas, k, 0 });
			Color[] haut = F(Blocks.TexTop[bloc]), cote = F(Blocks.TexSide[bloc]);
			var p = new Color[n * n];
			const int S = 3;
			for (int y = 0; y < n; y++)
				for (int x = 0; x < n; x++)
				{
					int r = 0, v = 0, b = 0, a = 0;
					for (int k = 0; k < S * S; k++)
					{
						Color c = Point((x + (k % S + 0.5f) / S) / n, (y + (k / S + 0.5f) / S) / n, haut, cote);
						r += c.R; v += c.G; b += c.B; a += c.A;
					}
					p[x + y * n] = new Color(r / (S * S), v / (S * S), b / (S * S), a / (S * S));
				}
			t = new Texture2D(g, n, n);
			t.SetData(p);
			return _faites[(bloc, n)] = t;
		}

		// Un point de l'icône (0 à 1) : dessus en pleine lumière, face gauche moyenne, face droite sombre.
		private static Color Point(float x, float y, Color[] haut, Color[] cote)
		{
			const float L = 0.445f, Q = 0.2225f, H = 0.51f, Y0 = 0.0225f;
			float dx = (x - 0.5f) / L, dy = (y - Y0) / Q;
			float u = (dx + dy) / 2f, w = (dy - dx) / 2f;
			if (u >= 0f && u < 1f && w >= 0f && w < 1f)
				return Texel(haut, u, w, 1f);
			if (dx is < -1f or >= 1f)
				return default;
			float s = dx < 0f ? dx + 1f : dx;
			float bord = dx < 0f ? Y0 + Q + Q * s : Y0 + 2f * Q - Q * s;
			float t = (y - bord) / H;
			return t is < 0f or >= 1f ? default : Texel(cote, s, t, dx < 0f ? 0.78f : 0.58f);
		}

		private static Color Texel(Color[] f, float u, float v, float k)
		{
			Color c = f[Math.Min(15, (int)(u * 16f)) + Math.Min(15, (int)(v * 16f)) * 16];
			if (c.A < 128)
				return default;
			return new Color((int)(c.R * k), (int)(c.G * k), (int)(c.B * k), 255);
		}
	}
}
