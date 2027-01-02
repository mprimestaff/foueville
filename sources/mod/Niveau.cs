using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria.ID;

namespace Foueville
{
	// Le petit monde plat caché dans une faille : des blocs, des bêtes, des pièces, et un coffre au bout. Tout se compte en blocs de Terraria.
	public class Niveau
	{
		public const int L = 400, H = 30;
		public const float Large = 1.25f, Haut = 2.65f;
		public readonly ushort[] Bloc = new ushort[L * H]; // le numéro de la tuile, plus un ; zéro : de l'air
		public readonly List<Bete> Betes = new();
		public readonly List<Vector2> Pieces = new();
		public int Theme, Prises, Coeurs = 5, Chutes;
		public Vector2 Pos, Vit, Coffre;
		public bool Sol, Gagne, Perdu;
		public int Sens = 1;
		public float Temps, Invu, Coup = 1f, Saut, Mur, Pas, Fin;
		public const int Pique = TileID.Spikes;
		private readonly Random _h;

		public class Bete { public Vector2 Pos, Vit; public int Vie, Type; public float T, Touche; public bool Vole; }

		private static readonly (int Dessus, int Dedans, int Mur)[] Terres =
		{
			(TileID.Grass, TileID.Dirt, TileID.WoodBlock), (TileID.SnowBlock, TileID.IceBlock, TileID.BorealWood), (TileID.Sand, TileID.Sandstone, TileID.SandstoneBrick), (TileID.Stone, TileID.Stone, TileID.GrayBrick), (TileID.HallowedGrass, TileID.Dirt, TileID.PearlstoneBrick)
		};

		public Niveau(int graine)
		{
			_h = new Random(graine);
			Theme = _h.Next(Terres.Length);
			Batir();
			Revenir();
		}

		public int A(int x, int y) => x < 0 || x >= L ? 2 : y < 0 || y >= H ? 0 : Bloc[y * L + x];
		public bool Plein(int x, int y) => A(x, y) is > 0 and var b && b - 1 != Pique && b - 1 != TileID.Platforms;
		private void Mettre(int x, int y, int t) { if (x >= 0 && x < L && y >= 0 && y < H) Bloc[y * L + x] = (ushort)(t + 1); }

		private void Colonne(int x, int y) { var t = Terres[Theme]; for (int j = y; j < H; j++) Mettre(x, j, j == y ? t.Dessus : t.Dedans); }

		private void Batir()
		{
			int x = 0, y = 21, avant = -1;
			void Plat(int n) { for (int i = 0; i < n; i++) Colonne(x++, y); }
			void Slime(int a, int b) { if (b > a) Betes.Add(new Bete { Pos = new(_h.Next(a, b) + 0.5f, y), Vie = 2, Type = Theme switch { 1 => NPCID.IceSlime, 2 => NPCID.SandSlime, 3 => NPCID.BlackSlime, 4 => NPCID.IlluminantSlime, _ => _h.Next(2) == 0 ? NPCID.BlueSlime : NPCID.GreenSlime }, T = (float)_h.NextDouble() }); }
			void Ligne(int a, int n, int haut) { for (int i = 0; i < n; i++) Pieces.Add(new(a + i * 2 + 0.5f, haut)); }
			Plat(13);
			while (x < L - 34)
			{
				int q = _h.Next(7);
				if (q == avant) q = (q + 1) % 7;
				avant = q;
				int de = x;
				switch (q)
				{
					case 0: // un pré, et ses slimes
						Plat(_h.Next(11, 16)); Slime(de + 3, x - 1); Slime(de + 5, x - 1); if (_h.Next(2) == 0) Slime(de + 6, x - 1);
						break;
					case 1: // un trou
					{
						Plat(3); int n = _h.Next(4, 7); Ligne(x, n / 2, y - 6); x += n; Plat(5);
						break;
					}
					case 2: // des marches, en haut ou en bas
					{
						int s = y > 23 ? -1 : y < 15 ? 1 : _h.Next(2) == 0 ? -1 : 1;
						for (int i = 0; i < 4; i++) { Plat(3); y = Math.Clamp(y + 2 * s, 13, 25); }
						Plat(4); Slime(x - 4, x);
						break;
					}
					case 3: // des planches au-dessus des piques
					{
						Plat(3);
						int n = _h.Next(3, 5);
						for (int i = 0; i < n; i++)
						{
							int w = 7;
							for (int j = 0; j < w; j++) { for (int k = y + 4; k < H; k++) Mettre(x + j, k, k == y + 4 ? Pique : Terres[Theme].Dedans); }
							int py = y - 1 - (i % 2) * 3;
							for (int j = 2; j < 6; j++) Mettre(x + j, py, TileID.Platforms);
							Ligne(x + 3, 1, py - 2);
							x += w;
						}
						Plat(6);
						break;
					}
					case 4: // une tour à franchir, avec un passage en bas ou en haut
					{
						Plat(5);
						int b = Terres[Theme].Mur;
						for (int i = 0; i < 7; i++) { Colonne(x + i, y); for (int j = 1; j <= 4; j++) Mettre(x + i, y - j, b); }
						for (int i = 0; i < 3; i++) Mettre(x - 3 + i, y - 2, TileID.Platforms);
						Ligne(x + 1, 3, y - 6);
						Betes.Add(new Bete { Pos = new(x + 3.5f, y - 9), Vie = 2, Type = Theme == 4 ? NPCID.IlluminantBat : Theme == 1 ? NPCID.IceBat : NPCID.DemonEye, Vole = true, T = (float)_h.NextDouble() * 5f });
						x += 7; Plat(5);
						break;
					}
					case 5: // des piques au sol
					{
						Plat(4);
						for (int i = 0; i < 3; i++) { int n = _h.Next(2, 4); for (int j = 0; j < n; j++) { Colonne(x, y); Mettre(x, y - 1, Pique); x++; } Plat(5); }
						break;
					}
					default: // des yeux qui volent au-dessus d'un long pré
						Plat(13);
						for (int i = 0; i < 2; i++) Betes.Add(new Bete { Pos = new(de + 5 + i * 6, y - 4 - i), Vie = 2, Type = Theme == 4 ? NPCID.Pixie : Theme == 1 ? NPCID.IceBat : Theme == 3 ? NPCID.CaveBat : NPCID.DemonEye, Vole = true, T = i * 2.4f });
						Slime(de + 4, x - 2);
						break;
				}
			}
			while (x < L) Plat(1);
			int c = L - 14; // le socle du coffre
			for (int i = -3; i <= 3; i++) for (int j = 1; j <= (Math.Abs(i) < 2 ? 2 : Math.Abs(i) < 3 ? 1 : 0); j++) Mettre(c + i, y - j, Terres[Theme].Mur);
			Coffre = new(c + 0.5f, y - 2);
			_depart = new(4.5f, 21f);
		}

		private Vector2 _depart;
		public void Revenir() => (Pos, Vit, Invu, Saut, Mur, Sens) = (_depart, Vector2.Zero, 1.6f, 0f, _depart.X - 19f, 1);

		private void Mal(float dx)
		{
			if (Invu > 0f) return;
			Coeurs--; Invu = 1.7f; Touche = true;
			Vit = new(dx * 11f, -13f);
			if (Coeurs <= 0) Perdu = true;
		}
		public bool Touche, Pris, Tue, Saute; // ce qui vient de se passer, pour les bruits

		private bool Libre(float x, float y, float l, float h)
		{
			for (int i = (int)MathF.Floor(x - l / 2f + 0.001f); i <= (int)MathF.Floor(x + l / 2f - 0.001f); i++)
				for (int j = (int)MathF.Floor(y - h + 0.001f); j <= (int)MathF.Floor(y - 0.001f); j++)
					if (Plein(i, j)) return false;
			return true;
		}

		// Un pas de temps. « va » : -1 à gauche, 1 à droite.
		public void Avancer(float dt, int va, bool saut, bool descend, bool frappe)
		{
			Touche = Pris = Tue = Saute = false;
			if (Gagne || Perdu) { Fin += dt; return; }
			Temps += dt; Invu -= dt; Coup += dt / 0.32f;
			if (Temps > 5f) Mur += dt * (6.2f + Math.Min(2.2f, Temps * 0.03f));
			if (va != 0) Sens = va;
			float voulu = va * 11.5f;
			Vit.X += Math.Clamp(voulu - Vit.X, -dt * (Sol ? 62f : 42f), dt * (Sol ? 62f : 42f));
			_appui = saut && !_tenu ? 0.13f : _appui - dt; // appuyer un peu trop tôt, ou un peu trop tard, compte quand même
			_bord = Sol ? 0.09f : _bord - dt;
			_tenu = saut;
			if (_bord > 0f && _appui > 0f) { Vit.Y = -19f; Saut = 0.24f; Sol = false; Saute = true; _appui = _bord = 0f; }
			if (Saut > 0f && saut) { Saut -= dt; Vit.Y = -19f; } else { Saut = 0f; Vit.Y = Math.Min(36f, Vit.Y + 88f * dt); }
			if (frappe && Coup >= 1f) Coup = 0f;
			// À l'horizontale, avec la petite marche que Terraria monte toute seule.
			float nx = Pos.X + Vit.X * dt;
			if (Libre(nx, Pos.Y, Large, Haut)) Pos.X = nx;
			else if (Sol && Libre(nx, MathF.Ceiling(Pos.Y - 0.01f) - 1f, Large, Haut)) Pos = new(nx, MathF.Ceiling(Pos.Y - 0.01f) - 1f);
			else Vit.X = 0f;
			float ny = Pos.Y + Vit.Y * dt;
			Sol = false;
			if (Vit.Y >= 0f)
			{
				int bas = (int)MathF.Floor(ny);
				bool pose = !Libre(Pos.X, ny, Large, 0.5f);
				if (!pose && !descend && bas > (int)MathF.Floor(Pos.Y - 0.01f) | MathF.Abs(Pos.Y - bas) < 0.001f)
					for (int i = (int)MathF.Floor(Pos.X - Large / 2f); i <= (int)MathF.Floor(Pos.X + Large / 2f); i++) if (A(i, bas) == TileID.Platforms + 1 && Pos.Y <= bas + 0.02f) pose = true;
				if (pose) { Pos.Y = MathF.Floor(ny + 0.0001f); if (!Libre(Pos.X, Pos.Y, Large, Haut)) Pos.Y = MathF.Ceiling(Pos.Y) - (Libre(Pos.X, Pos.Y - 1f, Large, Haut) ? 1f : 0f); Vit.Y = 0f; Sol = true; }
				else Pos.Y = ny;
			}
			else if (Libre(Pos.X, ny, Large, Haut)) Pos.Y = ny;
			else (Vit.Y, Saut) = (0f, 0f);
			if (Sol) Pas += MathF.Abs(Vit.X) * dt;
			if (Sol && Pos.X > _depart.X + 34f && Invu <= 0f && Plein((int)Pos.X - 2, (int)MathF.Floor(Pos.Y)) && Plein((int)Pos.X + 2, (int)MathF.Floor(Pos.Y)) && A((int)Pos.X + 2, (int)MathF.Floor(Pos.Y) - 1) == 0) _depart = Pos; // on ne recommence jamais de trop loin
			for (int i = (int)MathF.Floor(Pos.X - 0.4f); i <= (int)MathF.Floor(Pos.X + 0.4f); i++)
				for (int j = (int)MathF.Floor(Pos.Y - 2f); j <= (int)MathF.Floor(Pos.Y + 0.1f); j++) if (A(i, j) == Pique + 1) Mal(-Sens * 0.6f);
			Pieces.RemoveAll(p => { bool pris = MathF.Abs(p.X - Pos.X) < 1.3f && p.Y > Pos.Y - 3.6f && p.Y < Pos.Y + 0.6f; if (pris) { Prises++; Pris = true; } return pris; });
			if (Pos.Y > H + 6f || Mur > Pos.X) // tombé, ou rattrapé par la 3D
			{
				Chutes++; Coeurs--; Touche = true;
				if (Coeurs <= 0) { Perdu = true; return; }
				Revenir();
				return;
			}
			foreach (Bete b in Betes) Bouger(b, dt);
			Betes.RemoveAll(b => b.Vie <= 0);
			if (MathF.Abs(Pos.X - Coffre.X) < 1.6f && Pos.Y > Coffre.Y - 3f && Pos.Y <= Coffre.Y + 0.6f) Gagne = true;
		}
		private bool _tenu;
		private float _appui, _bord;

		private void Bouger(Bete b, float dt)
		{
			b.T += dt; b.Touche -= dt;
			float d = Pos.X - b.Pos.X;
			if (MathF.Abs(d) > 32f) return;
			if (b.Vole)
			{
				Vector2 la = new(Pos.X - 0.1f * d, Pos.Y - 1.4f + MathF.Sin(b.T * 2.1f) * 3.4f), v = la - b.Pos;
				float max = b.Touche > 0f ? 9f : 5.2f;
				b.Vit += (v / Math.Max(1f, v.Length()) * max - b.Vit) * Math.Min(1f, dt * 1.6f);
				b.Pos += b.Vit * dt;
			}
			else
			{
				b.Vit.Y = Math.Min(34f, b.Vit.Y + 70f * dt);
				float nx = b.Pos.X + b.Vit.X * dt, ny = b.Pos.Y + b.Vit.Y * dt;
				if (Libre(nx, b.Pos.Y, 1.6f, 1.1f)) b.Pos.X = nx; else b.Vit.X = 0f;
				if (Libre(b.Pos.X, ny, 1.6f, 1.1f)) b.Pos.Y = ny;
				else { if (b.Vit.Y > 0f) { b.Pos.Y = MathF.Floor(ny); b.Vit.X *= 0.7f; if (b.T > 1.5f) { b.T = (float)_h.NextDouble() * 0.5f; b.Vit = new(Math.Sign(d) * 5.5f, -15f); } else if (b.Vit.Y > 0f) b.Vit.Y = 0f; } else b.Vit.Y = 0f; }
				if (b.Pos.Y > H + 4f) b.Vie = 0;
			}
			float bh = b.Vole ? 1.2f : 1.1f;
			if (Coup is > 0.05f and < 0.8f && b.Touche <= 0f) // un coup d'épée devant soi
			{
				float dx = (b.Pos.X - Pos.X) * Sens, dy = b.Pos.Y - bh / 2f - (Pos.Y - 1.4f);
				if (dx is > -1.2f and < 4f && MathF.Abs(dy) < 3f) Blesser(b, 1, Sens);
			}
			if (b.Vie <= 0 || b.Touche > 0.2f) return;
			if (MathF.Abs(b.Pos.X - Pos.X) < 1.3f && b.Pos.Y > Pos.Y - Haut && b.Pos.Y - bh < Pos.Y)
			{
				if (Vit.Y > 4f && Pos.Y < b.Pos.Y - bh * 0.35f) { Blesser(b, 2, 0); Vit.Y = -17f; Saut = 0.1f; } // on lui saute dessus
				else Mal(Math.Sign(Pos.X - b.Pos.X));
			}
		}

		private void Blesser(Bete b, int n, int sens)
		{
			b.Vie -= n; b.Touche = 0.35f;
			b.Vit = new(sens * 9f, -9f);
			if (b.Vie <= 0) Tue = true;
		}
	}
}
