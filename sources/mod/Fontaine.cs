using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using TerraVoxel.World;

namespace Foueville
{
	// La fontaine de la place : un grand bassin, une vasque sur son pied, et l'eau qui jaillit du sommet.
	// Les blocs font partie du monde (voir Village) ; les jets sont dessinés par-dessus, en petits cubes.
	public static class Fontaine
	{
		public const string Etape = "Fontaine";
		public const int Recul = 8; // on arrive devant la fontaine, pas dedans
		private const int Images = 16;
		private const float Cadence = 0.1f; // le temps qu'une goutte met à prendre la place de la suivante
		private static readonly object[] _corps = new object[Images];

		public static bool Debout => Etat.Fonde && Etat.Batis.Contains(Etape);
		public static void Vider() => Array.Clear(_corps);

		public static bool Bassin(int dx, int dz) => dx * dx + dz * dz <= 18;
		private static bool Bord(int dx, int dz)
		{
			if (Bassin(dx, dz)) return false;
			for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) if (Bassin(dx + i, dz + j)) return true;
			return false;
		}

		public enum Bloc { Vide, Pierre, Marbre, Or, Fond, Eau }

		// Ce qu'il y a à « h » blocs au-dessus du sol de la place.
		public static Bloc Plan(int dx, int dz, int h)
		{
			int d = dx * dx + dz * dz;
			bool coin = Math.Abs(dx) == 4 && Math.Abs(dz) == 4;
			if (h == 0) return Bassin(dx, dz) ? Bloc.Fond : Bloc.Pierre;
			if (h <= 2 && Bord(dx, dz)) return h == 2 && !coin ? Bloc.Marbre : Bloc.Pierre;
			if (h == 3 && coin) return Bloc.Or;
			if (h <= 4 && d <= (h is 1 or 4 ? 2 : 1)) return Bloc.Marbre;
			if (h <= 2 && Bassin(dx, dz)) return Bloc.Eau;
			if (h == 5 && d <= 5) return Bloc.Marbre;
			if (h is 6 or 7 or 8 && d == 0) return h == 8 ? Bloc.Or : Bloc.Marbre;
			if (h == 6 && d <= 2) return Bloc.Eau;
			if (h == 6 && d <= 5) return Bloc.Pierre;
			return Bloc.Vide;
		}

		private static object Image(int n)
		{
			if (_corps[n] != null) return _corps[n];
			var pal = new Texture2D(Main.instance.GraphicsDevice, 4, 1);
			pal.SetData(new Color[] { new(236, 251, 255), new(160, 221, 255), new(96, 186, 246), new(60, 150, 224) });
			return _corps[n] = Grappins.Corps(Gouttes(n), pal, 4, 1, 11f);
		}

		internal static List<Grappins.Quad> Gouttes(int n)
		{
			var f = new List<Grappins.Quad>();
			void Jet(int gouttes, float tour, float r0, float r1, float y0, float a, float b, float gros)
			{
				for (int k = 0; k < 8; k++)
				{
					float t = (k + tour) * MathF.PI / 4f;
					for (int i = 0; i < gouttes; i++)
					{
						float u = (i + n / (float)Images) / gouttes, r = MathHelper.Lerp(r0, r1, u), g = gros * (1.15f - 0.45f * u);
						Grappins.Cube(f, new Vector3(MathF.Sin(t) * r, y0 + a * u - b * u * u, MathF.Cos(t) * r), new Vector3(g, g * 1.25f, g), u < 0.16f || u > 0.88f ? 0.125f : (i + k) % 2 == 0 ? 0.375f : 0.625f);
					}
				}
			}
			Jet(11, 0f, 0.2f, 1.5f, 9f, 7.2f, 9.4f, 0.11f);      // du sommet à la vasque
			Jet(14, 0.5f, 2.45f, 3.7f, 6.9f, 2.5f, 6.5f, 0.13f);   // de la vasque au bassin
			for (int i = 0; i < 3; i++) // la gerbe du milieu
			{
				float u = (i + n / (float)Images) / 3f, g = 0.15f - 0.05f * u;
				Grappins.Cube(f, new Vector3(0f, 9.1f + 1.3f * u, 0f), new Vector3(g, 0.24f, g), i == 2 ? 0.125f : 0.375f);
			}
			return f;
		}

		public static void Peindre(VoxelWorld w, Vector3 oeil, Action<object, Matrix, Vector3> dessin)
		{
			if (!Debout) return;
			var c = new Vector3(Etat.X + 0.5f, Etat.Sol, Etat.Z + 0.5f);
			if (Vector3.DistanceSquared(c, oeil) > 120f * 120f) return;
			float t = Main.GlobalTimeWrappedHourly / Cadence;
			dessin(Image((int)((t - MathF.Floor(t)) * Images) % Images), Matrix.CreateTranslation(c - oeil), c + new Vector3(0f, 10f, 0f));
		}
	}
}
