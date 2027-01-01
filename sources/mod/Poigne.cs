using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TerraVoxel.Rendering.PlayerModel;

namespace Foueville
{
	// Le jeu collait l'objet contre le côté du bras, à l'endroit que voulaient les images en 2D. Ici le manche passe dans le poing.
	public static class Poigne
	{
		private static readonly Dictionary<int, Vector2> _prises = new();
		public static void Vider() => _prises.Clear();

		// Où la main serre l'objet, en parts de l'image depuis le coin en bas à gauche. Une arme ou un outil se tient par le manche, le reste par le milieu.
		public static Vector2 Prise(int type, bool manche, Func<(Color[] P, int L, int H)> image)
		{
			if (!manche) return new Vector2(0.5f);
			if (_prises.TryGetValue(type, out Vector2 r)) return r;
			r = new Vector2(0.16f);
			try
			{
				var (p, l, h) = image();
				int mieux = int.MaxValue, bx = 0, by = 0;
				for (int y = 0; y < h; y++)
					for (int x = 0; x < l; x++)
						if (p[y * l + x].A > 100 && x + (h - 1 - y) < mieux) (mieux, bx, by) = (x + (h - 1 - y), x, h - 1 - y);
				float loin = Math.Clamp(Math.Min(l, h) * 0.13f, 3f, 7f); // le milieu du manche, un peu au-dessus du pommeau
				if (mieux < int.MaxValue) r = new Vector2((bx + loin + 0.5f) / l, (by + loin + 0.5f) / h);
			}
			catch (Exception) { }
			return _prises[type] = r;
		}

		public static void Serrer(UseView u, ref UsePose.Placed r, Vector2 prise, Vector2 coin, Vector2 haut, Vector2 droite)
		{
			if (r.Turns) return; // bu, levé, tourné vers soi : le jeu le place déjà dans la main
			r.At.X = r.Hand.X;
			if (u.Style != UsePose.Swing) return;
			r.From = coin + (droite - coin) * prise.X + (haut - coin) * prise.Y;
			r.At = r.Hand;
		}
	}
}
