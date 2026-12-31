using System;
using System.Collections.Generic;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria.ModLoader;
using TerraVoxel.World;

namespace Foueville
{
	// 3D Terraria range les images de tous les meubles sur une seule planche de 2048 x 2048, rangée par rangée, avec beaucoup de trous.
	// Une fois pleine, plus aucun nouveau meuble ne pouvait être posé (donc plus d'atelier, et des crafts impossibles).
	// Ici chaque image va dans le trou libre où elle s'ajuste le mieux.
	public class RangePlanche : ModSystem
	{
		private delegate bool OrigRanger(ObjectSheet soi, Color[] image, int l, int h, out int x, out int y);
		private delegate bool Ranger(OrigRanger orig, ObjectSheet soi, Color[] image, int l, int h, out int x, out int y);

		private static readonly FieldInfo Bas = typeof(ObjectSheet).GetField("_rowY", BindingFlags.Instance | BindingFlags.NonPublic);
		private static readonly FieldInfo Haut = typeof(ObjectSheet).GetField("_rowTall", BindingFlags.Instance | BindingFlags.NonPublic);
		private static readonly List<Rectangle> _libres = new();
		private static readonly List<Rectangle> _coupes = new();
		private static int _generation = -1, _fond;
		public static long Aire;
		public static int Refus;
		public static readonly Dictionary<(int, int), int> Tailles = new();

		public override void Load() =>
			Protection.Brancher(typeof(ObjectSheet), "TryAdd", (Ranger)Placer, typeof(Color[]), typeof(int), typeof(int), typeof(int).MakeByRefType(), typeof(int).MakeByRefType());

		public override void Unload() { _libres.Clear(); _generation = -1; }

		private static bool Placer(OrigRanger orig, ObjectSheet soi, Color[] image, int l, int h, out int x, out int y)
		{
			x = y = 0;
			if (image == null || l < 1 || h < 1 || image.Length < l * h || l > 2046 || h > 2046)
				return false;
			lock (_libres)
			{
				if (_generation != soi.Generation)
				{
					(_generation, _fond, Aire, Refus) = (soi.Generation, (int)Bas.GetValue(soi) + (int)Haut.GetValue(soi) + 1, 0, 0);
					Tailles.Clear();
					_libres.Clear();
					if (_fond <= 2) _fond = 1;
					_libres.Add(new Rectangle(1, _fond, ObjectSheet.Size - 1, ObjectSheet.Size - _fond));
				}
				int lg = l + 1, hg = h + 1, choix = -1, court = int.MaxValue, long_ = int.MaxValue; // un pixel vide entre deux images
				for (int i = 0; i < _libres.Count; i++)
				{
					Rectangle r = _libres[i];
					if (r.Width < lg || r.Height < hg) continue;
					int a = Math.Min(r.Width - lg, r.Height - hg), b = Math.Max(r.Width - lg, r.Height - hg);
					if (a < court || a == court && b < long_) (choix, court, long_) = (i, a, b);
				}
				Aire += lg * hg;
				Tailles[(l, h)] = Tailles.GetValueOrDefault((l, h)) + 1;
				if (choix < 0) { Refus++; return false; }
				var pris = new Rectangle(_libres[choix].X, _libres[choix].Y, lg, hg);
				Couper(pris);
				(x, y) = (pris.X, pris.Y);
				Color[] planche = soi.Pixels;
				for (int i = 0; i < h; i++)
					Array.Copy(image, i * l, planche, x + (y + i) * ObjectSheet.Size, l);
				_fond = Math.Max(_fond, y + h);
				Bas.SetValue(soi, _fond);
				Haut.SetValue(soi, 0);
				Toucher.Invoke(soi, new object[] { new Rectangle(x, y, l, h) });
				Compter.Invoke(soi, new object[] { soi.Pictures + 1 });
				return true;
			}
		}

		private static readonly MethodInfo Toucher = typeof(ObjectSheet).GetMethod("Touch", BindingFlags.Instance | BindingFlags.NonPublic);
		private static readonly MethodInfo Compter = typeof(ObjectSheet).GetProperty("Pictures").GetSetMethod(true);

		// Retire « pris » de tous les trous libres, puis jette les trous contenus dans un autre.
		private static void Couper(Rectangle pris)
		{
			_coupes.Clear();
			for (int i = _libres.Count - 1; i >= 0; i--)
			{
				Rectangle r = _libres[i];
				if (!r.Intersects(pris)) continue;
				_libres[i] = _libres[^1];
				_libres.RemoveAt(_libres.Count - 1);
				if (pris.X > r.X) _coupes.Add(new Rectangle(r.X, r.Y, pris.X - r.X, r.Height));
				if (pris.Right < r.Right) _coupes.Add(new Rectangle(pris.Right, r.Y, r.Right - pris.Right, r.Height));
				if (pris.Y > r.Y) _coupes.Add(new Rectangle(r.X, r.Y, r.Width, pris.Y - r.Y));
				if (pris.Bottom < r.Bottom) _coupes.Add(new Rectangle(r.X, pris.Bottom, r.Width, r.Bottom - pris.Bottom));
			}
			for (int i = 0; i < _coupes.Count; i++)
			{
				bool dedans = false;
				for (int k = 0; k < _coupes.Count && !dedans; k++)
					dedans = k != i && _coupes[k].Contains(_coupes[i]) && (_coupes[k] != _coupes[i] || k < i);
				for (int k = 0; k < _libres.Count && !dedans; k++)
					dedans = _libres[k].Contains(_coupes[i]);
				if (!dedans) _libres.Add(_coupes[i]);
			}
		}
	}
}
