using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Rendering;
using TerraVoxel.Rendering.PlayerModel;

namespace Foueville
{
	// Skins Minecraft : l'image habille un corps aux mesures et aux formes du personnage de Terraria, avec la seconde couche en relief. Les animations restent celles de 3D Terraria.
	// Le skin est gardé à côté du personnage et envoyé aux autres joueurs.
	public class Skins : ModSystem
	{
		public const int Cote = 64;

		public class Skin
		{
			public Color[] P;
			public bool Fin; // bras de 3 pixels
			public Texture2D Image;
			public byte[] Paquet;
		}

		private static readonly System.Reflection.FieldInfo Faces = typeof(PlayerModelLive.Drawn).GetField("Faces", Jeu.Tout);
		private static readonly Skin[] De = new Skin[Main.maxPlayers + 1];
		private delegate PlayerBody.Pose OrigDebout(VoxelGame soi);
		private delegate PlayerModelLive.Drawn OrigModele(PlayerBody soi, Player j);

		private class Fait { public PlayerModelLive.Drawn Source, Notre; public Skin Skin; }
		private static readonly ConditionalWeakTable<object, Fait> Corps = new();

		public override void Load()
		{
			if (Main.dedServ)
				return;
			Forge.Charger(Mod);
			Brancher();
			// Changé en loup, le joueur ne doit pas rester debout au milieu de la bête.
			Protection.Brancher(typeof(VoxelGame), "StandingPose", (Func<OrigDebout, VoxelGame, PlayerBody.Pose>)((orig, g) => Main.LocalPlayer.mount.Active && Main.LocalPlayer.mount.Type == MountID.Wolf ? null : orig(g)));
			Protection.Brancher(typeof(PlayerBody), "ModelOf", (Func<OrigModele, PlayerBody, Player, PlayerModelLive.Drawn>)Modele, typeof(Player));
		}

		public override void Unload() { Array.Clear(De); Forge.Vider(); }

		// Les mannequins et les aperçus sont aussi des « joueurs » : on ne prend que les vrais.
		public static Skin Celui(Player j) => j == null || j.whoAmI < 0 || j.whoAmI >= De.Length || !ReferenceEquals(Main.player[j.whoAmI], j) ? null : De[j.whoAmI];
		public static void Mettre(int qui, Skin s) => De[qui] = s;
		private static readonly bool[] Servis = new bool[Main.maxPlayers + 1];
		public static void Partir(int qui) => (De[qui], Servis[qui]) = (null, false);
		public override void OnWorldUnload() { Array.Clear(De); Array.Clear(Servis); }

		private static PlayerModelLive.Drawn Modele(OrigModele orig, PlayerBody soi, Player j)
		{
			return Habiller(soi, orig(soi, j), j);
		}

		public static PlayerModelLive.Drawn Habiller(object cle, PlayerModelLive.Drawn d, Player j)
		{
			Skin s = Celui(j);
			if (d?.Pieces == null || s == null || Faces?.GetValue(d) == null || d.Pieces.Any(p => p.Name == "statue"))
				return d;
			Fait f = Corps.GetOrCreateValue(cle);
			if (f.Notre == null || f.Source != d || f.Skin != s || f.Notre.Vertices.IsDisposed)
			{
				f.Notre?.Dispose();
				(f.Source, f.Skin) = (d, s);
				PlayerLook tenue = null;
				try { tenue = PlayerModelLive.LookOf(j); } catch { } // ses accessoires
				PlayerModelLive.Drawn Faire(PlayerLook l) => Construire(d, s, j.head > 0 && !ArmorIDs.Head.Sets.DrawFullHair[j.head], j.body > 0, j.legs > 0 || j.wearsRobe, j.head, j.body, j.legs, l);
				try { f.Notre = Faire(tenue); }
				catch (Exception e) { Foueville.Moi.Logger.Warn("Accessoires laissés de côté : " + e); f.Notre = Faire(null); }
			}
			return f.Notre ?? d;
		}

		// ---- Ne garder que l'armure du modèle d'origine ----
		// Le corps de Terraria est peint d'une couleur témoin (sans vert). Tout ce qui sort de cette couleur est retiré : il reste l'armure, les vêtements et les accessoires.

		private static bool _temoin;
		private static readonly Color Temoin = new(255, 0, 255);
		private static readonly ConditionalWeakTable<PlayerLayers.Canvases, object> Marques = new();
		private static readonly ConditionalWeakTable<PlayerLayers.Canvases, PlayerLook> Tenues = new();
		private delegate PlayerLook OrigLook(Player j);
		private delegate PlayerLayers.Canvases OrigLay(PlayerLook l, IPlayerPictures p, int corps, int jambes);
		private delegate PlayerSculpt.Model OrigBuild(PlayerLayers.Canvases c);

		private static void Brancher()
		{
			Protection.Brancher(typeof(PlayerModelLive), "LookOf", (Func<OrigLook, Player, PlayerLook>)((orig, j) =>
			{
				PlayerLook l = orig(j);
				_temoin = Celui(j) != null;
				if (_temoin)
					l.SkinColor = l.HairColor = l.EyeColor = l.ShirtColor = l.UnderShirtColor = l.PantsColor = l.ShoeColor = Temoin;
				if (_temoin) l.BeardHairColor = false; // sinon la barbe prendrait la couleur témoin et disparaîtrait
				return l;
			}), typeof(Player));
			Protection.Brancher(typeof(PlayerLayers), "Lay", (Func<OrigLay, PlayerLook, IPlayerPictures, int, int, PlayerLayers.Canvases>)((orig, l, p, a, b) =>
			{
				bool t = l.SkinColor == Temoin && l.PantsColor == Temoin;
				PlayerLook nu = Forge.Depouiller(l);
				PlayerLayers.Canvases c = orig(t ? nu : Forge.Deshabiller(nu), t ? new SansYeux { De = p } : p, a, b);
				if (t && c != null) Marques.AddOrUpdate(c, c);
				if (c != null) Tenues.AddOrUpdate(c, l);
				return c;
			}), typeof(PlayerLook), typeof(IPlayerPictures), typeof(int), typeof(int));
			Protection.Brancher(typeof(PlayerSculpt), "Build", (Func<OrigBuild, PlayerLayers.Canvases, PlayerSculpt.Model>)((orig, c) =>
			{
				PlayerSculpt.Model m = orig(c);
				try { if (Tenues.TryGetValue(c, out PlayerLook l)) { if (!Marques.TryGetValue(c, out _)) { Armures.Embellir(m, Forge.Trouver(0, l.Head) != null ? 0 : l.Head, Forge.Trouver(1, l.Body) != null ? 0 : l.Body, Forge.Trouver(2, l.Legs) != null ? 0 : l.Legs, l.SkinColor, l.HairColor); Forge.Poser(m, l.Head, l.Body, l.Legs, l); } } }
				catch (Exception e) { Foueville.Moi.Logger.Warn("Armure laissée simple : " + e); }
				if (Marques.TryGetValue(c, out _)) Retirer(m);
				return m;
			}), typeof(PlayerLayers.Canvases));
		}

		// Le blanc des yeux n'est pas teinté : on ne le fait pas dessiner du tout.
		private class SansYeux : IPlayerPictures
		{
			public IPlayerPictures De;
			public TileSheet Skin(int variant, int part) => part == 1 ? null : De.Skin(variant, part);
			public TileSheet Hair(int s) => De.Hair(s);
			public TileSheet HairAlt(int s) => De.HairAlt(s);
			public TileSheet ArmorHead(int s) => De.ArmorHead(s);
			public TileSheet ArmorBody(int s) => De.ArmorBody(s);
			public TileSheet ArmorLegs(int s) => De.ArmorLegs(s);
			public TileSheet Accessory(Accessory k, int s) => De.Accessory(k, s);
		}

		private static void Retirer(PlayerSculpt.Model m)
		{
			if (m.Pieces.Any(p => p.Name == "statue"))
				return;
			bool Peau(VertexPositionColorTexture v)
			{
				int i = (int)(v.TextureCoordinate.X * m.ColoursWide) + (int)(v.TextureCoordinate.Y * m.ColoursTall) * m.ColoursWide;
				Color c = i >= 0 && i < m.Colours.Length ? m.Colours[i] : default;
				return c.G == 0 && c.R > 0 && c.B > 0 && Math.Abs(c.R - c.B) <= 48;
			}
			VertexPositionColorTexture[] Trier(VertexPositionColorTexture[] v, params List<PlayerSculpt.Piece>[] listes)
			{
				var r = new List<VertexPositionColorTexture>();
				foreach (PlayerSculpt.Piece p in listes.SelectMany(l => l))
				{
					int debut = r.Count / 4;
					for (int q = p.First; q < p.First + p.Quads && q * 4 + 3 < v.Length; q++)
						if (!Peau(v[q * 4]))
							for (int e = 0; e < 4; e++) r.Add(v[q * 4 + e]);
					(p.First, p.Quads) = (debut, r.Count / 4 - debut);
				}
				return r.ToArray();
			}
			VertexPositionColorTexture un = m.Body.Vertices[0];
			m.Body.Vertices = Trier(m.Body.Vertices, m.Pieces);
			m.Bent = Trier(m.Bent, m.Halves, m.Thighs);
			if (m.Body.Vertices.Length == 0) // le jeu refuse un modèle vide
			{
				m.Body.Vertices = new[] { un, un, un, un };
				m.Pieces.Add(new PlayerSculpt.Piece { Name = "vide", First = 0, Quads = 1 });
			}
			m.Body.Quads = m.Body.Vertices.Length / 4;
		}

		// ---- Le corps ----

		private class Maille
		{
			public readonly List<VertexPositionColorTexture> V = new();
			public float L, H, Y0; // taille de l'image, et où commence le skin dedans
			public int N => V.Count / 4;

			public void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, float u0, float v0, float u1, float v1)
			{
				float o = n.Y > 0.5f ? 1f : n.Y < -0.5f ? 0.62f : MathF.Abs(n.X) > 0.5f ? 0.84f : 0.93f;
				var t = new Color(o, o, o, 1f);
				const float e = 0.02f;
				Vector2 U(float u, float v) => new(u / L, (v + Y0) / H);
				Vector2 ta = U(u0 + e, v0 + e), tb = U(u1 - e, v0 + e), tc = U(u1 - e, v1 - e), td = U(u0 + e, v1 - e);
				if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) > 0f)
					(b, d, tb, td) = (d, b, td, tb);
				V.Add(new(a, t, ta));
				V.Add(new(b, t, tb));
				V.Add(new(c, t, tc));
				V.Add(new(d, t, td));
			}
		}

		private enum Forme { Tete, Corps, Bras, Jambe }

		// Les coins qu'on enlève pour retrouver les arêtes adoucies du personnage de Terraria.
		private static bool Coupe(Forme f, int i, int j, int k, int l, int h, int p)
		{
			int ex = Math.Min(i, l - 1 - i), ez = Math.Min(k, p - 1 - k), e = ex + ez;
			return f switch
			{
				Forme.Tete => e < 1 || j == 0 && (ex == 0 || ez == 0) || j == 1 && e < 2 || j == h - 1 && (ex == 0 || ez == 0) && e < 2,
				Forme.Bras => e == 0 || j == 0 && ez == 0,
				Forme.Jambe => e == 0 && !(j >= 9 && k == p - 1), // la botte garde son bout
				_ => e == 0
			};
		}

		// Un membre : les pixels du skin, posés sur les mesures du personnage de Terraria. La seconde couche ressort en relief.
		// « ligne0 » et « ligne1 » ne gardent qu'une tranche de haut en bas (coude, genou).
		private static void Membre(Maille m, Skin s, Forme forme, int u, int v, int u2, int v2, int l, int h, int p, Vector3 bas, Vector3 taille, float relief, int ligne0, int ligne1, float sens)
		{
			bool Plein(int i, int j, int k) => i >= 0 && i < l && j >= ligne0 && j < ligne1 && k >= 0 && k < p && !Coupe(forme, i, j, k, l, h, p);
			Vector3 P(int i, int j, int k) => new(bas.X + (l - i) * taille.X / l, bas.Y + taille.Y - j * taille.Y / h, bas.Z + k * taille.Z / p);
			(int, int) Pixel(int cote, int i, int j, int k, int a, int b) => cote switch
			{
				0 => (a + p + i, b + p + j), 1 => (a + 2 * p + l + l - 1 - i, b + p + j), 2 => (a + k, b + p + j),
				3 => (a + p + l + p - 1 - k, b + p + j), 4 => (a + p + i, b + k), _ => (a + p + l + i, b + k)
			};
			var q = new Vector3[4];
			var o = new Vector3[4];
			void Poser(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, (int x, int y) t)
			{
				(a.X, b.X, c.X, d.X, n.X) = (a.X * sens, b.X * sens, c.X * sens, d.X * sens, n.X * sens);
				m.Face(a, b, c, d, n, t.x, t.y, t.x + 1, t.y + 1);
			}
			for (int i = 0; i < l; i++)
				for (int j = ligne0; j < ligne1; j++)
					for (int k = 0; k < p; k++)
					{
						if (!Plein(i, j, k))
							continue;
						Vector3 A = P(i, j, k), B = P(i + 1, j + 1, k + 1);
						for (int c = 0; c < 6; c++)
						{
							if (c switch { 0 => Plein(i, j, k + 1), 1 => Plein(i, j, k - 1), 2 => Plein(i - 1, j, k), 3 => Plein(i + 1, j, k), 4 => Plein(i, j - 1, k), _ => Plein(i, j + 1, k) })
								continue;
							Vector3 n;
							switch (c)
							{
								case 0: n = Vector3.UnitZ; (q[0], q[1], q[2], q[3]) = (new(A.X, A.Y, B.Z), new(B.X, A.Y, B.Z), new(B.X, B.Y, B.Z), new(A.X, B.Y, B.Z)); break;
								case 1: n = -Vector3.UnitZ; (q[0], q[1], q[2], q[3]) = (new(B.X, A.Y, A.Z), new(A.X, A.Y, A.Z), new(A.X, B.Y, A.Z), new(B.X, B.Y, A.Z)); break;
								case 2: n = Vector3.UnitX; (q[0], q[1], q[2], q[3]) = (new(A.X, A.Y, A.Z), new(A.X, A.Y, B.Z), new(A.X, B.Y, B.Z), new(A.X, B.Y, A.Z)); break;
								case 3: n = -Vector3.UnitX; (q[0], q[1], q[2], q[3]) = (new(B.X, A.Y, B.Z), new(B.X, A.Y, A.Z), new(B.X, B.Y, A.Z), new(B.X, B.Y, B.Z)); break;
								case 4: n = Vector3.UnitY; (q[0], q[1], q[2], q[3]) = (new(A.X, A.Y, A.Z), new(B.X, A.Y, A.Z), new(B.X, A.Y, B.Z), new(A.X, A.Y, B.Z)); break;
								default: n = -Vector3.UnitY; (q[0], q[1], q[2], q[3]) = (new(A.X, B.Y, A.Z), new(B.X, B.Y, A.Z), new(B.X, B.Y, B.Z), new(A.X, B.Y, B.Z)); break;
							}
							var (dx, dy) = Pixel(c, i, j, k, u2, v2);
							if (relief <= 0f || s.P[dy * Cote + dx].A < 128)
							{
								Poser(q[0], q[1], q[2], q[3], n, Pixel(c, i, j, k, u, v));
								continue;
							}
							for (int e = 0; e < 4; e++) o[e] = q[e] + n * relief;
							Poser(o[0], o[1], o[2], o[3], n, (dx, dy));
							Vector3 milieu = (q[0] + q[2]) * 0.5f;
							for (int e = 0; e < 4; e++) // la tranche du relief
								Poser(q[e], q[(e + 1) % 4], o[(e + 1) % 4], o[e], Vector3.Normalize((q[e] + q[(e + 1) % 4]) * 0.5f - milieu), (dx, dy));
						}
					}
		}

		private static readonly HashSet<string> Remplacees = new() { "head", "chest", "near arm", "far arm", "near leg", "far leg", "vide" };

		private static PlayerModelLive.Drawn Construire(PlayerModelLive.Drawn d, Skin s, bool casque, bool plastron, bool jambieres, int tete = 0, int corps = 0, int jambes = 0, PlayerLook look = null)
		{
			Texture2D c = d.Colours, c0 = c;
			if (c == null || c.IsDisposed)
				return null;
			Forge.Piece[] portees = Forge.Portees(tete, corps, jambes, look);
			var (fl, fh) = Forge.Empiler(portees);
			int l = Math.Max(Math.Max(c.Width, Cote), fl), h = c.Height + Cote + fh;
			casque &= d.Pieces.FirstOrDefault(p => p.Name == "head") is { Quads: > 60 }; // oreilles et petits bijoux : la tête reste entière
			if (portees[0] != null) casque = !portees[0].Leger;
			var image = new Color[l * h];
			Color[] Verser(Texture2D t, bool skin)
			{
				var r = new Color[l * h];
				var q = new Color[t.Width * t.Height];
				t.GetData(q);
				for (int y = 0; y < Math.Min(t.Height, c.Height); y++)
					Array.Copy(q, y * t.Width, r, y * l, Math.Min(t.Width, l));
				if (skin)
					for (int y = 0; y < Cote; y++)
						Array.Copy(s.P, y * Cote, r, (y + c.Height) * l, Cote);
				return r;
			}
			image = Verser(c, true);
			int[] bas = Forge.Verser(portees, image, l, c.Height + Cote);
			for (int y = c.Height; y < c.Height + Cote; y++) // la première couche n'a pas de trous
				for (int x = 0; x < Cote; x++)
					image[y * l + x].A = 255;
			var m = new Maille { L = l, H = h, Y0 = c.Height };
			var pieces = new List<PlayerSculpt.Piece>();
			var pres = d.Pieces.FirstOrDefault(p => p.Name == "near arm");
			float sens = pres != null && pres.Joint.X < 0f ? -1f : 1f;
			int bras = s.Fin ? 3 : 4;
			const float bx = 7f, bl = 4.4f;

			var faces = (VertexPositionColorTexture[])Faces.GetValue(d);
			Color Lu(Vector2 u)
			{
				int x = (int)(u.X * c0.Width), y = (int)(u.Y * c0.Height);
				return x >= 0 && x < c0.Width && y >= 0 && y < c0.Height ? image[y * l + x] : default;
			}
			// Les vêtements deviennent une couche de skin : mêmes pixels et mêmes formes que le personnage.
			var couches = new Dictionary<string, List<VertexPositionColorTexture>>();
			foreach (PlayerSculpt.Piece p in d.Pieces)
			{
				bool te = p.Name == "head", co = p.Name == "chest", br = p.Name is "near arm" or "far arm", ja = p.Name is "near leg" or "far leg";
				if (!(te || co || br || ja) || p.Quads < 15 || p.Quads > 2500) continue;
				if (portees[te ? 0 : co || br ? 1 : 2] != null) continue; // cette pièce est sculptée
				int cote = (p.Name.StartsWith("near") ? 1 : -1) * (int)sens;
				var e = new Couche.Entree { V = new(faces.AsSpan(p.First * 4, p.Quads * 4).ToArray()), Couleur = Lu, L = 8, H = 12, P = 4 };
				Forme forme = te ? Forme.Tete : co ? Forme.Corps : br ? Forme.Bras : Forme.Jambe;
				if (te) { Couche.Tete(e); e.Cornes = casque ? Armures.Ornement(tete) : 0; if (!casque) (e.Boucher, e.Relief) = (false, 1.3f); }
				else if (co) { (e.De0, e.De1, e.Bas, e.Taille) = (new(-7, 11, -5), new(7, 27, 5), new(-7, 11, -5), new(14, 16, 10)); e.Miroir = true; }
				else if (br) { e.L = bras; Couche.Bras(e, cote); (e.Bas, e.Taille, e.CubesJusque, e.Seuil) = (new(cote > 0 ? bx : -bx - bl, 10, -4), new(bl, 18, 8), 3, 3f); }
				else { e.L = 4; e.Cubes = false; e.De0 = e.Bas = new(cote > 0 ? 1 : -7, 0, -4.5f); e.Taille = new(6, 12, 9); e.De1 = e.De0 + e.Taille; }
				e.Coupe = (i, j, k) => Coupe(forme, i, j, k, e.L, e.H, e.P);
				if (te || co) couches[p.Name] = Couche.Faire(e);
				else
				{
					var t = Couche.Faire(e, (0, 12), (0, 6), (6, 12));
					couches[p.Name] = t[0];
					if (ja) couches["cuisse " + p.Name] = t[1]; else (couches[p.Name + " upper"], couches[p.Name + " lower"]) = (t[1], t[2]);
				}
			}
			void Armure(string nom)
			{
				if (!couches.TryGetValue(nom, out var v)) return;
				foreach (VertexPositionColorTexture w in v)
				{
					VertexPositionColorTexture q = w;
					q.TextureCoordinate = new Vector2(w.TextureCoordinate.X * c0.Width / l, w.TextureCoordinate.Y * c0.Height / h);
					m.V.Add(q);
				}
			}

			PlayerSculpt.Piece Piece(string nom, Action quoi, Vector3 joint, Vector3 bout)
			{
				int debut = m.N;
				quoi();
				Armure(nom);
				if (Forge.Pour(nom) is { quoi: >= 0 } dessous && portees[dessous.quoi] is { Leger: false })
					for (int i = debut * 4; i < m.V.Count; i++) { var w = m.V[i]; w.Position = Forge.Serrer(portees[dessous.quoi], w.Position, dessous.quoi, nom == "chest", joint.X * sens); m.V[i] = w; }
				bool brille = false;
				if (Forge.Pour(nom) is { quoi: >= 0 } sculpte)
				{
					Forge.Ajouter(m.V, portees[sculpte.quoi], bas[sculpte.quoi], l, h, sens, sculpte.morceaux);
					for (int i = 3; i < portees.Length; i++) { int avant = m.V.Count; Forge.Ajouter(m.V, portees[i], bas[i], l, h, sens, sculpte.morceaux); brille |= m.V.Count > avant && portees[i].Lueur != null; }
				}
				Vector3 min = new(9999f), max = new(-9999f);
				for (int i = debut * 4; i < m.V.Count; i++)
					(min, max) = (Vector3.Min(min, m.V[i].Position), Vector3.Max(max, m.V[i].Position));
				Vector3 V(Vector3 q) => new(q.X * sens, q.Y, q.Z);
				return new PlayerSculpt.Piece { Name = nom.StartsWith("cuisse ") ? nom[7..] : nom, First = debut, Quads = m.N - debut, Cubes = m.N - debut, Min = min, Max = max, Joint = V(joint), End = V(bout), Glows = brille || Forge.Pour(nom) is { quoi: >= 0 } eclat && portees[eclat.quoi]?.Lueur != null };
			}
			// Mesures du personnage de Terraria : 44 de haut, grosse tête, bras fins, petites jambes.
			Vector3 epauleD = new(bx + bl / 2f, 25, 0), epauleG = new(-bx - bl / 2f, 25, 0), bas1 = new(0, -13, 0), coude = new(0, -6, 0);
			void BrasD(int a, int b) => Membre(m, s, Forme.Bras, 40, 16, 40, 32, bras, 12, 4, new(bx, 10, -4), new(bl, 18, 8), plastron ? 0f : 0.6f, a, b, sens);
			void BrasG(int a, int b) => Membre(m, s, Forme.Bras, 32, 48, 48, 48, bras, 12, 4, new(-bx - bl, 10, -4), new(bl, 18, 8), plastron ? 0f : 0.6f, a, b, sens);
			void JambeD(int a, int b) => Membre(m, s, Forme.Jambe, 0, 16, 0, 32, 4, 12, 4, new(1, 0, -4.5f), new(6, 12, 9), jambieres ? 0f : 0.5f, a, b, sens);
			void JambeG(int a, int b) => Membre(m, s, Forme.Jambe, 16, 48, 0, 48, 4, 12, 4, new(-7, 0, -4.5f), new(6, 12, 9), jambieres ? 0f : 0.5f, a, b, sens);

			pieces.Add(Piece("near leg", () => JambeD(0, 12), new(4, 11, 0), new(4, 1, 0)));
			pieces.Add(Piece("far leg", () => JambeG(0, 12), new(-4, 11, 0), new(-4, 1, 0)));
			pieces.Add(Piece("chest", () => Membre(m, s, Forme.Corps, 16, 16, 16, 32, 8, 12, 4, new(-7, 11, -5), new(14, 16, 10), plastron ? 0f : 0.6f, 0, 12, sens), new(0, 19, 0), new(0, 19, 0)));
			pieces.Add(Piece("head", () => Membre(m, s, Forme.Tete, 0, 0, 32, 0, 8, 8, 8, new(-9, 26, -8.5f), new(18, 18, 18), casque ? 0f : 1f, 0, 8, sens), new(0, 26, 0), new(0, 35, 0)));
			pieces.Add(Piece("near arm", () => BrasD(0, 12), epauleD, epauleD + bas1));
			pieces.Add(Piece("far arm", () => BrasG(0, 12), epauleG, epauleG + bas1));
			PlayerSculpt.Piece[] moities =
			{
				Piece("near arm upper", () => BrasD(0, 6), epauleD, epauleD + coude), Piece("near arm lower", () => BrasD(6, 12), epauleD + coude, epauleD + bas1),
				Piece("far arm upper", () => BrasG(0, 6), epauleG, epauleG + coude), Piece("far arm lower", () => BrasG(6, 12), epauleG + coude, epauleG + bas1)
			};
			PlayerSculpt.Piece[] cuisses = { Piece("cuisse near leg", () => JambeD(0, 6), new(4, 12, 0), new(4, 6, 0)), Piece("cuisse far leg", () => JambeG(0, 6), new(-4, 12, 0), new(-4, 6, 0)) };

			// Ailes, capes et accessoires : on garde ceux du jeu.
			foreach (PlayerSculpt.Piece p in d.Pieces)
			{
				if (Remplacees.Contains(p.Name) || p.Quads == 0 || p.Name == "skirt" && portees[2] != null || p.Name == "hung" && (portees[1] ?? portees[2]) != null)
					continue;
				int debut = m.N;
				for (int i = p.First * 4; i < (p.First + p.Quads) * 4; i++)
				{
					VertexPositionColorTexture q = faces[i];
					q.TextureCoordinate = new Vector2(q.TextureCoordinate.X * c.Width / l, q.TextureCoordinate.Y * c.Height / h);
					m.V.Add(q);
				}
				pieces.Add(new PlayerSculpt.Piece { Name = p.Name, First = debut, Quads = p.Quads, Cubes = p.Cubes, Min = p.Min, Max = p.Max, Glows = p.Glows, Joint = p.Joint, End = p.End });
			}
			Forge.Detacher(m.V, pieces, portees, bas, l, h, sens, look?.WingsHidden ?? false);
			if (d.Thighs?.FirstOrDefault(p => p.Name == "skirt") is { Quads: > 0 } robe && portees[2] == null)
			{
				int debut = m.N;
				for (int i = robe.First * 4; i < (robe.First + robe.Quads) * 4; i++)
				{
					VertexPositionColorTexture q = faces[i];
					q.TextureCoordinate = new Vector2(q.TextureCoordinate.X * c.Width / l, q.TextureCoordinate.Y * c.Height / h);
					m.V.Add(q);
				}
				cuisses = cuisses.Append(new PlayerSculpt.Piece { Name = "skirt", First = debut, Quads = robe.Quads, Cubes = robe.Cubes, Min = robe.Min, Max = robe.Max, Joint = robe.Joint, End = robe.End }).ToArray();
			}
			GraphicsDevice g = Main.instance.GraphicsDevice;
			VertexPositionColorTexture[] v = m.V.ToArray();
			var n = new PlayerModelLive.Drawn
			{
				Vertices = new VertexBuffer(g, VertexPositionColorTexture.VertexDeclaration, v.Length, BufferUsage.WriteOnly), Colours = new Texture2D(g, l, h), Pieces = pieces.ToArray(), Poses = d.Poses, Quads = m.N, Key = d.Key,
				WingFrames = d.WingFrames, WingsOnlyInAir = d.WingsOnlyInAir, Wings = d.Wings, WingsBright = d.WingsBright, Halves = moities, Thighs = cuisses,
				Arm = new PlayerSculpt.ArmShape { Shoulder = moities[0].Joint, Elbow = moities[1].Joint, Hand = moities[1].End, Mouth = new Vector3(0f, 29f, 9f), Outside = bl * 0.5f + 1f }
			};
			Faces.SetValue(n, v);
			n.Vertices.SetData(v);
			n.Colours.SetData(image);
			Color[] brillant = d.Glow is { IsDisposed: false } lueur ? Verser(lueur, false) : Forge.Brille(portees) ? new Color[l * h] : null;
			if (brillant != null)
			{
				Forge.Verser(portees, brillant, l, c.Height + Cote, true);
				n.Glow = new Texture2D(g, l, h);
				n.Glow.SetData(brillant);
			}
			return n;
		}

		// ---- Lire une image de skin ----

		public static Skin Lire(Color[] p, int l, int h)
		{
			if (l != 64 || h is not (32 or 64) || p.Length < l * h)
				return null;
			var q = new Color[Cote * Cote];
			Array.Copy(p, q, l * h);
			if (h == 32) // ancien format : la jambe et le bras gauches sont le miroir des droits
			{
				void Miroir(int u, int v, int u2, int v2)
				{
					void B(int x, int y, int lx, int ly, int bx, int by)
					{
						for (int j = 0; j < ly; j++)
							for (int i = 0; i < lx; i++) q[(v2 + by + j) * Cote + u2 + bx + i] = q[(v + y + j) * Cote + u + x + lx - 1 - i];
					}
					B(4, 0, 4, 4, 4, 0); B(8, 0, 4, 4, 8, 0);
					B(0, 4, 4, 12, 8, 4); B(4, 4, 4, 12, 4, 4); B(8, 4, 4, 12, 0, 4); B(12, 4, 4, 12, 12, 4);
				}
				Miroir(0, 16, 16, 48);
				Miroir(40, 16, 32, 48);
				bool vide = false; // certains vieux skins ont un chapeau tout noir au lieu d'être vide
				for (int j = 0; j < 16 && !vide; j++)
					for (int i = 32; i < 64; i++) vide |= q[j * Cote + i].A < 128;
				if (!vide)
					for (int j = 0; j < 16; j++) Array.Clear(q, j * Cote + 32, 32);
			}
			return new Skin { P = q, Fin = h == 64 && q[20 * Cote + 54].A < 128 && q[30 * Cote + 54].A < 128 };
		}

		public static Skin LirePng(byte[] f)
		{
			if (f == null || f.Length is < 60 or > 400_000)
				return null;
			using var flux = new MemoryStream(f);
			using Texture2D t = Texture2D.FromStream(Main.instance.GraphicsDevice, flux);
			if (t.Width != 64 || t.Height is not (32 or 64))
				return null;
			var p = new Color[t.Width * t.Height];
			t.GetData(p);
			return Lire(p, t.Width, t.Height);
		}

		public static Texture2D Image(Skin s)
		{
			if (s.Image == null || s.Image.IsDisposed)
			{
				s.Image = new Texture2D(Main.instance.GraphicsDevice, Cote, Cote);
				s.Image.SetData(s.P.Select(c => c.A < 128 ? Color.Transparent : new Color(c.R, c.G, c.B, (byte)255)).ToArray());
			}
			return s.Image;
		}

		// Aperçu de face, comme dans le menu de Minecraft.
		public static void Dessiner(SpriteBatch sb, Rectangle r, Skin s)
		{
			int k = Math.Max(1, Math.Min(r.Width / 18, r.Height / 34)), b = s.Fin ? 3 : 4, x = r.Center.X - 4 * k, y = r.Center.Y - 16 * k;
			Texture2D t = Image(s);
			sb.End();
			sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Main.UIScaleMatrix);
			void B(int dx, int dy, int u, int v, int l, int h, bool dessus)
			{
				var but = new Rectangle(x + dx * k, y + dy * k, l * k, h * k);
				if (dessus) but.Inflate(k / 3, k / 3);
				sb.Draw(t, but, new Rectangle(u, v, l, h), Color.White);
			}
			for (int c = 0; c < 2; c++)
			{
				bool d = c == 1;
				B(0, 20, 4, d ? 36 : 20, 4, 12, d);
				B(4, 20, d ? 4 : 20, 52, 4, 12, d);
				B(0, 8, 20, d ? 36 : 20, 8, 12, d);
				B(-b, 8, 44, d ? 36 : 20, b, 12, d);
				B(8, 8, d ? 52 : 36, 52, b, 12, d);
				B(0, 0, d ? 40 : 8, 8, 8, 8, d);
			}
			sb.End();
			sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Main.UIScaleMatrix);
		}

		// ---- Fichiers et Internet ----

		private static string Fichier(string perso) => Path.Combine(Main.SavePath, "Foueville", "skins", string.Concat(perso.Split(Path.GetInvalidFileNameChars())) + ".png");

		public static Skin Charger(string perso)
		{
			try { return File.Exists(Fichier(perso)) ? LirePng(File.ReadAllBytes(Fichier(perso))) : null; }
			catch (Exception e) { Foueville.Moi.Logger.Warn("Skin illisible : " + e.Message); return null; }
		}

		public static void Garder(string perso, Skin s)
		{
			string f = Fichier(perso);
			if (s == null) { File.Delete(f); return; }
			Directory.CreateDirectory(Path.GetDirectoryName(f));
			using var t = new Texture2D(Main.instance.GraphicsDevice, Cote, Cote);
			t.SetData(s.P);
			using FileStream flux = File.Create(f);
			t.SaveAsPng(flux, Cote, Cote);
		}

		private static readonly HttpClient Web = new() { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 400_000 };

		// Demande à Mojang le skin d'un compte Minecraft, à partir de son pseudo.
		public static void Demander(string pseudo, Action<Skin, string> fini)
		{
			pseudo = pseudo.Trim();
			if (!Regex.IsMatch(pseudo, "^[A-Za-z0-9_]{2,16}$"))
			{
				fini(null, "Ce n'est pas un pseudo Minecraft.");
				return;
			}
			Task.Run(async () =>
			{
				byte[] png = null;
				string erreur = null;
				try
				{
					HttpResponseMessage r = await Web.GetAsync("https://api.mojang.com/users/profiles/minecraft/" + pseudo);
					if (r.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.NoContent)
						erreur = "Aucun compte Minecraft ne porte ce pseudo.";
					else
					{
						r.EnsureSuccessStatusCode();
						string id = JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetString();
						if (!Regex.IsMatch(id ?? "", "^[0-9a-f]{32}$")) throw new InvalidDataException("identifiant");
						JsonElement profil = JsonDocument.Parse(await Web.GetStringAsync("https://sessionserver.mojang.com/session/minecraft/profile/" + id)).RootElement;
						string b64 = profil.GetProperty("properties").EnumerateArray().First(p => p.GetProperty("name").GetString() == "textures").GetProperty("value").GetString();
						JsonElement t = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(b64))).RootElement.GetProperty("textures");
						if (!t.TryGetProperty("SKIN", out JsonElement s))
							erreur = "Ce compte a le skin de base, il n'y a rien à importer.";
						else
						{
							Match m = Regex.Match(s.GetProperty("url").GetString() ?? "", "^https?://textures\\.minecraft\\.net/texture/([0-9a-f]+)$");
							if (!m.Success) throw new InvalidDataException("adresse du skin");
							png = await Web.GetByteArrayAsync("https://textures.minecraft.net/texture/" + m.Groups[1].Value);
						}
					}
				}
				catch (Exception e)
				{
					Foueville.Moi.Logger.Warn("Skin de " + pseudo + " : " + e.Message);
					erreur = "Impossible de joindre Minecraft. Réessaie plus tard.";
				}
				Main.QueueMainThreadAction(() =>
				{
					Skin s = null;
					try { if (png != null) s = LirePng(png); } catch (Exception) { }
					fini(s, s != null ? null : erreur ?? "Ce skin est illisible.");
				});
			});
		}

		// ---- En ligne ----

		public static byte[] Emballer(Skin s)
		{
			if (s.Paquet != null)
				return s.Paquet;
			var b = new byte[Cote * Cote * 4];
			for (int i = 0; i < s.P.Length; i++)
				(b[i * 4], b[i * 4 + 1], b[i * 4 + 2], b[i * 4 + 3]) = (s.P[i].R, s.P[i].G, s.P[i].B, s.P[i].A);
			using var m = new MemoryStream();
			using (var d = new DeflateStream(m, CompressionLevel.Optimal, true)) d.Write(b);
			return s.Paquet = m.ToArray();
		}

		private static Skin Deballer(byte[] p)
		{
			var b = new byte[Cote * Cote * 4];
			using var d = new DeflateStream(new MemoryStream(p), CompressionMode.Decompress);
			d.ReadExactly(b);
			if (d.ReadByte() != -1) return null;
			var c = new Color[Cote * Cote];
			for (int i = 0; i < c.Length; i++) c[i] = new Color(b[i * 4], b[i * 4 + 1], b[i * 4 + 2], b[i * 4 + 3]);
			Skin s = Lire(c, Cote, Cote);
			s.Paquet = p;
			return s;
		}

		public static void Envoyer(int qui, int a = -1, int sauf = -1)
		{
			ModPacket p = Foueville.Moi.GetPacket();
			p.Write((byte)9);
			p.Write((byte)qui);
			byte[] s = De[qui] == null ? Array.Empty<byte>() : Emballer(De[qui]);
			p.Write((ushort)s.Length);
			p.Write(s);
			p.Send(a, sauf);
		}

		public static void Recevoir(BinaryReader r, int de)
		{
			int qui = r.ReadByte(), n = r.ReadUInt16();
			byte[] p = r.ReadBytes(n);
			if (Main.netMode == NetmodeID.Server)
				qui = de; // chacun ne change que le sien
			if (qui >= Main.maxPlayers || n > 20_000 || p.Length != n)
				return;
			try { De[qui] = n == 0 ? null : Deballer(p); }
			catch (Exception e) when (e is InvalidDataException or EndOfStreamException) { return; }
			if (Main.netMode == NetmodeID.Server)
			{
				Envoyer(qui, -1, de);
				if (!Servis[de])
				{
					Servis[de] = true;
					for (int i = 0; i < Main.maxPlayers; i++)
						if (i != de && De[i] != null && Main.player[i].active) Envoyer(i, de);
				}
			}
		}

		public static bool AUnSkin(int j) => De[j] != null;

		public static void Changer(Skin s)
		{
			Garder(Main.LocalPlayer.name, s);
			De[Main.myPlayer] = s;
			if (Main.netMode == NetmodeID.MultiplayerClient)
				Envoyer(Main.myPlayer);
		}
	}

	public class SkinJoueur : ModPlayer
	{
		public override void OnEnterWorld()
		{
			Skins.Mettre(Player.whoAmI, Skins.Charger(Player.name));
			if (Main.netMode == NetmodeID.MultiplayerClient) // même sans skin : le serveur répond avec ceux des autres
				Skins.Envoyer(Player.whoAmI);
		}

		public override void PlayerDisconnect() { Skins.Partir(Player.whoAmI); Persos.Partir(Player.whoAmI); }
	}

	public class CmdSkin : ModCommand
	{
		public override string Command => "skin";
		public override CommandType Type => CommandType.Chat;
		public override string Usage => "/skin <pseudo Minecraft> ou /skin enlever";
		public override string Description => "Porte le skin d'un compte Minecraft";
		public override void Action(CommandCaller c, string input, string[] a)
		{
			if (a.Length == 0) { c.Reply(Usage, Jeu.Or); return; }
			if (a[0].ToLowerInvariant() is "enlever" or "retirer" or "off") { Skins.Changer(null); c.Reply("Tu as repris ton apparence Terraria.", Jeu.Or); return; }
			Chercher(a[0]);
		}

		public static void Chercher(string pseudo)
		{
			Ecran.Annoncer("Je cherche le skin de " + pseudo + "...");
			Skins.Demander(pseudo, (s, e) =>
			{
				if (s != null) Skins.Changer(s);
				Ecran.Annoncer(s != null ? "Skin de " + pseudo + " mis !" : e);
			});
		}
	}
}
