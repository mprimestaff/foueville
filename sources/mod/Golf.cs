using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.World;

namespace Foueville
{
	// Le golf : on pose une balle, on tient le clic pour doser, on relâche pour frapper, et on vise un drapeau.
	// Chacun calcule sa propre balle ; le serveur la montre seulement à ceux qui sont autour.
	public class Golf : ModSystem
	{
		public const float Rayon = 0.16f;
		private const float Pesanteur = 17f, Portee = 3.6f;

		public struct Coup { public float Force, Angle; public string Nom; }
		public class Balle { public Vector3 P, V, Depart; public int Type, Coups, Vieux; public bool Roule; public float Tourne; }

		private static Balle _mienne;
		private static readonly Dictionary<int, Balle> _autres = new();
		private static readonly uint[] _quand = new uint[256];
		private static bool _clic, _avant;
		private static float _dose;
		private static int _sens = 1, _tic;
		private delegate void OrigLire(VoxelGame j, GraphicsDevice g, bool verrou, bool manette, TriggersSet k, out float x, out float y, out bool gauche, out bool droite);
		private delegate void HookLire(OrigLire orig, VoxelGame j, GraphicsDevice g, bool verrou, bool manette, TriggersSet k, out float x, out float y, out bool gauche, out bool droite);

		public override void Load()
		{
			if (Main.dedServ) return;
			Type f = typeof(float).MakeByRefType(), b = typeof(bool).MakeByRefType();
			Protection.Brancher(typeof(VoxelGame), "ReadControls", (HookLire)Lire, typeof(GraphicsDevice), typeof(bool), typeof(bool), typeof(TriggersSet), f, f, b, b);
		}

		public override void ClearWorld() { _mienne = null; _autres.Clear(); _dose = 0f; Array.Clear(_quand); CerfsVolants.Vider(); }

		// Un club, une balle ou un cerf-volant en main : le clic gauche sert au jeu, pas à casser des blocs.
		private static void Lire(OrigLire orig, VoxelGame j, GraphicsDevice g, bool verrou, bool manette, TriggersSet k, out float x, out float y, out bool gauche, out bool droite)
		{
			orig(j, g, verrou, manette, k, out x, out y, out gauche, out droite);
			_clic = false;
			if (!Jeu.Pret || Main.LocalPlayer.dead) return;
			int t = Main.LocalPlayer.HeldItem.type;
			if (Club(t) is null && !EstBalle(t) && t != ItemID.GolfWhistle && !CerfsVolants.Est(t)) return;
			(_clic, gauche) = (gauche, false);
		}

		public static bool EstBalle(int t) => t == ItemID.GolfBall || t is >= ItemID.GolfBallDyedBlack and <= ItemID.GolfBallDyedYellow;

		public static Coup? Club(int t) => t switch
		{
			ItemID.GolfClubIron or ItemID.GolfClubStoneIron or ItemID.GolfClubMythrilIron or ItemID.GolfClubTitaniumIron => new Coup { Force = 23f, Angle = 0.58f, Nom = "Fer" },
			ItemID.GolfClubPutter or ItemID.GolfClubRustyPutter or ItemID.GolfClubLeadPutter or ItemID.GolfClubShroomitePutter => new Coup { Force = 11f, Angle = 0f, Nom = "Putter" },
			ItemID.GolfClubWedge or ItemID.GolfClubBronzeWedge or ItemID.GolfClubGoldWedge or ItemID.GolfClubDiamondWedge => new Coup { Force = 18f, Angle = 1.02f, Nom = "Wedge" },
			ItemID.GolfClubDriver or ItemID.GolfClubWoodDriver or ItemID.GolfClubPearlwoodDriver or ItemID.GolfClubChlorophyteDriver => new Coup { Force = 33f, Angle = 0.42f, Nom = "Driver" },
			_ => null
		};

		public override void PostUpdateInput()
		{
			if (Main.dedServ || !Jeu.Pret || Main.gameMenu) return;
			_tic++;
			int t = Main.LocalPlayer.HeldItem.type;
			bool appuie = _clic && !_avant, lache = !_clic && _avant;
			if (EstBalle(t) && appuie) Poser(t);
			else if (t == ItemID.GolfWhistle && appuie) Siffler();
			else if (Club(t) is { } c)
			{
				bool prete = _mienne is { Roule: false } && Vector3.Distance(_mienne.P, Jeu.Pos) < Portee;
				if (appuie && !prete) Ecran.Annoncer(_mienne == null ? "Pose d'abord une balle : prends-la en main et clique par terre" : _mienne.Roule ? "Attends que la balle s'arrête" : "Approche-toi de ta balle");
				if (_clic && prete)
				{
					_dose += _sens * 0.016f;
					if (_dose >= 1f) (_dose, _sens) = (1f, -1);
					if (_dose <= 0f && _sens < 0) (_dose, _sens) = (0f, 1);
				}
				else if (lache && prete && _dose > 0.04f) { Frapper(_mienne, c, _dose, Jeu.G.Player.LookDirection); SoundEngine.PlaySound(SoundID.Item126); Envoyer(); }
				if (!_clic) (_dose, _sens) = (0f, 1);
			}
			else (_dose, _sens) = (0f, 1);
			CerfsVolants.Avancer(t, appuie);
			_avant = _clic;

			if (_mienne != null)
			{
				if (_mienne.Roule) Suivre();
				if (_tic % (_mienne.Roule ? 6 : 120) == 0) Envoyer();
			}
			foreach (var (j, b) in _autres.ToList())
			{
				if (++b.Vieux > 300 || !Main.player[j].active) { _autres.Remove(j); continue; }
				if (b.Roule) Pas(Jeu.G.World, b);
			}
		}

		public static void Frapper(Balle b, Coup c, float dose, Vector3 regard)
		{
			var d = new Vector3(regard.X, 0f, regard.Z);
			d = d.LengthSquared() < 1e-4f ? Vector3.UnitZ : Vector3.Normalize(d);
			float f = c.Force * (0.15f + 0.85f * dose);
			(b.Depart, b.V, b.Roule) = (b.P, d * f * MathF.Cos(c.Angle) + Vector3.Up * f * MathF.Sin(c.Angle), true);
			b.Coups++;
		}

		private static void Poser(int type)
		{
			VoxelWorld w = Jeu.G.World;
			Vector3 o = Jeu.G.Player.EyePosition, d = Jeu.G.Player.LookDirection;
			for (float a = 0.5f; a < 7f; a += 0.05f)
			{
				Vector3 p = o + d * a;
				if (!Dur(w, p)) continue;
				p -= d * 0.05f;
				int y = (int)MathF.Floor(p.Y);
				if (!Dur(w, new Vector3(p.X, y - 0.5f, p.Z))) break; // il faut du sol dessous
				_mienne = new Balle { P = new Vector3(p.X, y + Rayon, p.Z), Type = type };
				_mienne.Depart = _mienne.P;
				SoundEngine.PlaySound(SoundID.Dig);
				Ecran.Annoncer("Balle posée. Prends un club, tiens le clic et relâche");
				Envoyer();
				return;
			}
			Ecran.Annoncer("Vise le sol, un peu plus près");
		}

		private static void Siffler()
		{
			SoundEngine.PlaySound(SoundID.Item128);
			if (_mienne == null) { Ecran.Annoncer("Tu n'as pas de balle en jeu"); return; }
			_mienne = null;
			Envoyer();
			Ecran.Annoncer("Balle ramassée");
		}

		private static void Suivre()
		{
			VoxelWorld w = Jeu.G.World;
			Balle b = _mienne;
			Pas(w, b);
			if (!w.IsLoaded((int)MathF.Floor(b.P.X), (int)MathF.Floor(b.P.Z)) || b.P.Y < -850f) { Rendre("Balle perdue au loin"); return; }
			if (w.LiquidAt(b.P.X, b.P.Y, b.P.Z) != 0) { SoundEngine.PlaySound(SoundID.Splash); Rendre("Dans l'eau"); return; }
			if (b.V.Length() < 9f && Drapeau(w, b.P) is { } trou)
			{
				int n = b.Coups;
				(b.Roule, b.V) = (false, Vector3.Zero);
				SoundEngine.PlaySound(SoundID.Item129);
				Ecran.Annoncer(n == 1 ? "TROU EN UN !" : $"Dans le trou en {n} coups");
				if (Main.netMode == NetmodeID.MultiplayerClient) { ModPacket p = Foueville.Moi.GetPacket(); p.Write((byte)19); p.Write((byte)2); p.Write((byte)Math.Min(250, n)); p.Send(); }
				_mienne = null;
				Envoyer();
				return;
			}
			if (!b.Roule) Envoyer();
		}

		private static void Rendre(string quoi)
		{
			(_mienne.P, _mienne.V, _mienne.Roule) = (_mienne.Depart, Vector3.Zero, false);
			_mienne.Coups++;
			Ecran.Annoncer(quoi + " : la balle revient, un coup de plus");
			Envoyer();
		}

		private static readonly List<ObjectRef> _objets = new();
		private static Vector3? Drapeau(VoxelWorld w, Vector3 p)
		{
			w.ObjectsNear((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y), (int)MathF.Floor(p.Z), 2, 2, _objets);
			foreach (ObjectRef o in _objets)
			{
				if (o.Kind?.Tile is not (TileID.GolfCupFlag or TileID.GolfHole)) continue;
				var q = new Vector3(o.X + 0.5f, o.Y, o.Z + 0.5f);
				if (new Vector2(q.X - p.X, q.Z - p.Z).Length() < 0.75f && Math.Abs(p.Y - q.Y) < 1.4f) return q;
			}
			return null;
		}

		// ---- Le mouvement ----

		private static bool Dur(VoxelWorld w, Vector3 p) => w.IsSolid((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y), (int)MathF.Floor(p.Z));
		public static void Pas(VoxelWorld w, Balle b) => Pas(p => Dur(w, p), b);

		public static void Pas(Func<Vector3, bool> dur, Balle b)
		{
			const float dt = 1f / 60f;
			int n = Math.Clamp((int)MathF.Ceiling(b.V.Length() * dt / 0.12f), 1, 12);
			float h = dt / n;
			for (int i = 0; i < n; i++)
			{
				b.V.Y -= Pesanteur * h;
				Vector3 p = b.P;
				p.X += b.V.X * h;
				if (dur(new(p.X + Math.Sign(b.V.X) * Rayon, p.Y, p.Z))) { p.X = b.P.X; b.V.X *= -0.55f; }
				p.Z += b.V.Z * h;
				if (dur(new(p.X, p.Y, p.Z + Math.Sign(b.V.Z) * Rayon))) { p.Z = b.P.Z; b.V.Z *= -0.55f; }
				p.Y += b.V.Y * h;
				if (b.V.Y < 0f && dur(new(p.X, p.Y - Rayon, p.Z)))
				{
					p.Y = MathF.Floor(p.Y - Rayon) + 1f + Rayon;
					b.V.Y = b.V.Y < -2.2f ? -b.V.Y * 0.42f : 0f;
					float v = new Vector2(b.V.X, b.V.Z).Length(), frein = (b.V.Y > 0f ? 0.35f : 3.4f * h) + v * 0.5f * h;
					float k = v <= frein ? 0f : (v - frein) / v;
					(b.V.X, b.V.Z) = (b.V.X * k, b.V.Z * k);
					if (b.V.Y == 0f && k == 0f) { (b.P, b.V, b.Roule) = (p, Vector3.Zero, false); return; }
				}
				else if (b.V.Y > 0f && dur(new(p.X, p.Y + Rayon, p.Z))) { p.Y = b.P.Y; b.V.Y *= -0.3f; }
				b.P = p;
			}
			b.Tourne += b.V.Length() * dt / Rayon;
		}

		// ---- Réseau ----

		private static void Envoyer()
		{
			if (Main.netMode != NetmodeID.MultiplayerClient) return;
			ModPacket p = Foueville.Moi.GetPacket();
			p.Write((byte)19);
			if (_mienne == null) p.Write((byte)1);
			else { p.Write((byte)0); Ecrire(p, _mienne); }
			p.Send();
		}

		private static void Ecrire(BinaryWriter w, Balle b)
		{
			w.Write(b.P.X); w.Write(b.P.Y); w.Write(b.P.Z); w.Write(b.V.X); w.Write(b.V.Y); w.Write(b.V.Z); w.Write((short)b.Type); w.Write(b.Roule);
		}

		private static bool Net(Vector3 v, float max) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z) && v.LengthSquared() < max * max;

		public static void Recevoir(BinaryReader r, int de)
		{
			bool serveur = Main.netMode == NetmodeID.Server;
			int qui = serveur ? de : r.ReadByte();
			byte sorte = r.ReadByte();
			Balle b = sorte == 0 ? new Balle { P = new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), V = new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), Type = r.ReadInt16(), Roule = r.ReadBoolean() } : null;
			int coups = sorte == 2 ? r.ReadByte() : 0;
			if (b != null && (!Net(b.P, 1e6f) || !Net(b.V, 80f) || !EstBalle(b.Type))) return;
			if (!serveur) { if (qui != Main.myPlayer) { if (b == null) _autres.Remove(qui); else _autres[qui] = b; } return; }
			if (sorte == 2)
			{
				if (_quand[de] != 0 && Main.GameUpdateCount - _quand[de] < 120) return;
				_quand[de] = Main.GameUpdateCount;
				Factions.Dire(-1, coups <= 1 ? $"{Main.player[de].name} a fait un trou en un !" : $"{Main.player[de].name} a mis sa balle dans le trou en {coups} coups.", Jeu.Or);
				return;
			}
			if (sorte > 1 || Factions.PosServeur(de) is not { } ici || b != null && Vector3.Distance(b.P, ici) > 400f) return;
			for (int j = 0; j < 255; j++)
			{
				if (j == de || !Main.player[j].active || b != null && (Factions.PosServeur(j) is not { } la || Vector3.Distance(la, b.P) > 130f)) continue;
				ModPacket p = Foueville.Moi.GetPacket();
				p.Write((byte)19); p.Write((byte)de); p.Write(sorte);
				if (b != null) Ecrire(p, b);
				p.Send(j);
			}
		}

		// ---- Dessin ----

		private static readonly Dictionary<int, object> _corps = new();
		private static object _point;

		private static object Corps(int type)
		{
			if (_corps.TryGetValue(type, out object c)) return c;
			Main.instance.LoadItem(type);
			Texture2D t = TextureAssets.Item[type].Value;
			var px = new Color[t.Width * t.Height];
			t.GetData(px);
			Color[] tri = px.Where(p => p.A > 200).OrderByDescending(p => p.R * 3 + p.G * 6 + p.B).ToArray();
			Color T(float f) { Color q = tri.Length == 0 ? Color.White : tri[(int)(tri.Length * f)]; return new Color(q.R, q.G, q.B, (byte)255); }
			var pal = new Texture2D(Main.instance.GraphicsDevice, 4, 1);
			pal.SetData(new[] { T(0.05f), T(0.2f), T(0.35f), T(0.5f) });
			var f = new List<Grappins.Quad>();
			const float r = Rayon;
			foreach (var (x, y, z, i) in new[] { (1f, 0.62f, 0.62f, 0), (0.62f, 1f, 0.62f, 1), (0.62f, 0.62f, 1f, 0), (0.86f, 0.86f, 0.5f, 1), (0.86f, 0.5f, 0.86f, 0), (0.5f, 0.86f, 0.86f, 1) }) Grappins.Cube(f, Vector3.Zero, new Vector3(x, y, z) * r, i + 0.5f);
			return _corps[type] = Grappins.Corps(f, pal, 4, 1, 1f);
		}

		public static void Peindre(VoxelWorld w, Vector3 oeil, Action<object, Matrix, Vector3> dessin)
		{
			void Une(Balle b)
			{
				if (Vector3.DistanceSquared(b.P, oeil) > 140f * 140f) return;
				Vector3 a = Vector3.Cross(Vector3.Up, b.V);
				Matrix m = a.LengthSquared() > 1e-4f ? Matrix.CreateFromAxisAngle(Vector3.Normalize(a), b.Tourne) : Matrix.Identity;
				dessin(Corps(b.Type), m * Matrix.CreateTranslation(b.P - oeil), b.P + Vector3.Up * 0.3f);
			}
			if (_mienne != null) Une(_mienne);
			foreach (Balle b in _autres.Values) Une(b);
			// La direction et la force, en pointillés devant la balle.
			if (_mienne is { Roule: false } && _dose > 0f && Club(Main.LocalPlayer.HeldItem.type) is { } c)
			{
				if (_point == null)
				{
					var pal = new Texture2D(Main.instance.GraphicsDevice, 4, 1);
					pal.SetData(new[] { Jeu.Or, Jeu.Or, Jeu.Or, Jeu.Or });
					var f = new List<Grappins.Quad>();
					Grappins.Cube(f, Vector3.Zero, new Vector3(0.07f), 0.5f);
					_point = Grappins.Corps(f, pal, 4, 1, 1f);
				}
				var b = new Balle { P = _mienne.P };
				Frapper(b, c, _dose, Jeu.G.Player.LookDirection);
				for (int i = 1; i <= 42 && b.Roule; i++) { Pas(w, b); if (i % 6 == 0) dessin(_point, Matrix.CreateTranslation(b.P - oeil), b.P); }
			}
		}

		public static void Dessiner(SpriteBatch sb)
		{
			int t = Main.LocalPlayer.HeldItem.type;
			if (Club(t) is not { } c) return;
			int l = 240, x = (Main.screenWidth - l) / 2, y = Main.screenHeight - 176;
			if (_mienne != null)
				Dessin.Texte(sb, $"{c.Nom}   Coup {_mienne.Coups + 1}   Balle à {(int)Vector3.Distance(_mienne.P, Jeu.Pos)} blocs", Main.screenWidth / 2f, y - 26, null, 0.9f, 0.5f);
			if (_dose <= 0f) return;
			Dessin.Rond(sb, new Rectangle(x - 3, y - 3, l + 6, 20), Dessin.Bord * 0.9f);
			Dessin.Plein(sb, new Rectangle(x, y, (int)(l * _dose), 14), Color.Lerp(Jeu.Vert, Jeu.Rouge, _dose));
		}

		// ---- Se procurer le matériel ----

		public override void AddRecipes()
		{
			void R(int objet, int n, int atelier, params (int, int)[] prix)
			{
				Recipe r = Recipe.Create(objet, n);
				foreach (var (o, q) in prix) if (o == ItemID.Wood) r.AddRecipeGroup(RecipeGroupID.Wood, q); else if (o == ItemID.IronBar) r.AddRecipeGroup(RecipeGroupID.IronBar, q); else r.AddIngredient(o, q);
				r.AddTile(atelier).Register();
			}
			R(ItemID.GolfBall, 1, TileID.WorkBenches, (ItemID.Gel, 5), (ItemID.StoneBlock, 2));
			R(ItemID.GolfClubIron, 1, TileID.Anvils, (ItemID.IronBar, 3), (ItemID.Wood, 4));
			R(ItemID.GolfClubPutter, 1, TileID.Anvils, (ItemID.IronBar, 2), (ItemID.Wood, 4));
			R(ItemID.GolfClubWedge, 1, TileID.Anvils, (ItemID.IronBar, 3), (ItemID.Wood, 3));
			R(ItemID.GolfClubDriver, 1, TileID.Anvils, (ItemID.IronBar, 2), (ItemID.Wood, 8));
			R(ItemID.GolfWhistle, 1, TileID.Anvils, (ItemID.IronBar, 2));
			for (int i = 0; i < 6; i++) R(ItemID.GolfCupFlagWhite + i, 1, TileID.WorkBenches, (ItemID.Wood, 2), (ItemID.Cobweb, 5));
			for (int i = 0; i < 5; i++) R(ItemID.KiteBlue + i, 1, TileID.WorkBenches, (ItemID.Wood, 5), (ItemID.Silk, 2), (ItemID.Cobweb, 10));
			foreach (int k in CerfsVolants.Rares) R(k, 1, TileID.Loom, (ItemID.Silk, 6), (ItemID.Wood, 5), (ItemID.Cobweb, 20), (ItemID.FallenStar, 1));
		}
	}
}
