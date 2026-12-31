using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameInput;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Net.Game;
using TerraVoxel.Rendering;
using TerraVoxel.World;

namespace Foueville
{
	// Carte en relief : une maquette du monde déjà exploré, qu'on tourne à la souris, avec les territoires en couleur.
	public class Carte : ModSystem
	{
		private const int T = 32;
		private static int R => Math.Clamp((int)(_distance * 0.034f) + 3, 7, 15); // la zone montrée grandit quand on s'éloigne

		private class Morceau
		{
			public VertexBuffer V;
			public IndexBuffer I;
			public int N, Version, Pas = 1;
			public long Etat;
			public uint Fait;
			public void Jeter() { V?.Dispose(); I?.Dispose(); V = null; I = null; }
		}

		private static readonly Dictionary<(int, int), Morceau> _morceaux = new();
		private static readonly List<VertexPositionColor> _v = new();
		private static readonly List<int> _i = new();
		private static BasicEffect _effet;
		private static RenderTarget2D _image;
		private static Vector3 _centre;
		private static float _lacet = 0.7f, _tangage = 0.85f, _distance = 190f;
		private static int _mx, _my, _base;
		private static float _lacetV = 0.7f, _tangageV = 0.85f, _distanceV = 190f;
		private static Vector3 _but;
		private static bool _tient;
		private static Matrix _vue, _proj;
		private static MapMemory _memoire;
		private static Color[] _haut, _feuilles;
		private static Color _eau;
		private static MapColours _source;

		// Les couleurs brutes du jeu sont faites pour être éclairées : à plat elles piquent les yeux.
		private static Color Doux(Color c)
		{
			float g = c.R * 0.3f + c.G * 0.59f + c.B * 0.11f;
			return new Color((int)MathHelper.Lerp(g, c.R, 0.62f) + 6, (int)(MathHelper.Lerp(g, c.G, 0.62f) * 0.96f), (int)(MathHelper.Lerp(g, c.B, 0.62f) * 0.86f));
		}
		public static int Construits => _morceaux.Values.Count(m => m.N > 0);

		public override void Load() { if (!Main.dedServ) Main.OnPreDraw += Rendre; }

		public override void Unload()
		{
			if (Main.dedServ)
				return;
			Main.OnPreDraw -= Rendre;
			Main.QueueMainThreadAction(() => { Vider(); _effet?.Dispose(); _image?.Dispose(); _effet = null; _image = null; });
		}

		public override void ClearWorld() { if (!Main.dedServ) Main.QueueMainThreadAction(Vider); }

		private static void Vider()
		{
			foreach (Morceau m in _morceaux.Values) m.Jeter();
			_morceaux.Clear();
			_iles.Clear();
			_memoire = null;
		}

		public static void Ouvrir()
		{
			_centre = _but = Jeu.Pos;
			_base = int.MinValue;
			_tient = false;
			(Terrains, _attendre) = (false, true);
			(_mx, _my) = (Main.mouseX, Main.mouseY);
		}

		public static void Vue(float lacet, float tangage, float distance) => (_lacet, _tangage, _distance, _lacetV, _tangageV, _distanceV) = (lacet, tangage, distance, lacet, tangage, distance);

		public static string Ou => $"centre={_centre} but={_but} base={_base0} dist={_distance:0} lacet={_lacet:0.00} morceaux={_morceaux.Count} iles={_iles.Count(i => i.Value.dessous != int.MinValue)}";

		// Point du sol (à la hauteur du centre) sous un pixel de l'écran.
		private static Vector3? Sous(float mx, float my)
		{
			var v = new Viewport(0, 0, Main.screenWidth, Main.screenHeight);
			Vector3 a = v.Unproject(new Vector3(mx, my, 0f), _proj, _vue, Matrix.Identity), b = v.Unproject(new Vector3(mx, my, 1f), _proj, _vue, Matrix.Identity), d = b - a;
			if (d.Y > -0.001f)
				return null;
			Vector3 p = a + d * ((_centre.Y - a.Y) / d.Y);
			return Vector3.Distance(p, _centre) < _distance * 6f ? p : null;
		}

		// Clic gauche : on attrape la carte et elle suit la souris. Clic droit : tourner. ZQSD ou flèches : avancer. Molette : zoom vers la souris.
		public static void Souris()
		{
			int mx = Main.mouseX, my = Main.mouseY, dx = mx - _mx, dy = my - _my;
			Main.LocalPlayer.mouseInterface = true;
			if (Main.instance.IsActive && _vue != default)
			{
				MouseState s = Mouse.GetState();
				bool gauche = s.LeftButton == ButtonState.Pressed, droite = s.RightButton == ButtonState.Pressed || s.MiddleButton == ButtonState.Pressed;
				if (gauche && _tient && (dx != 0 || dy != 0) && Sous(_mx, _my) is { } avant && Sous(mx, my) is { } apres)
				{
					Vector3 d = avant - apres;
					d.Y = 0;
					_but += d;
					_centre += d; // tout de suite, pour que le terrain reste collé à la souris
				}
				else if (droite && Math.Abs(dx) + Math.Abs(dy) < 500)
				{
					_lacetV += dx * 0.006f;
					_tangageV = Math.Clamp(_tangageV + dy * 0.005f, 0.5f, 1.5f);
				}
				if (gauche && !_tient) _bouge = 0f;
				if (gauche) _bouge += Math.Abs(dx) + Math.Abs(dy);
				if (!gauche && _tient && _bouge < 8f && !_surBouton && !_attendre) Cliquer(); // un clic, pas un glissement
				_tient = gauche;
				if (!gauche) _attendre = false;
				KeyboardState c = Keyboard.GetState();
				TriggersSet t = PlayerInput.Triggers.Current;
				float ax = (t.Right || c.IsKeyDown(Keys.Right) ? 1 : 0) - (t.Left || c.IsKeyDown(Keys.Left) ? 1 : 0), az = (t.Up || c.IsKeyDown(Keys.Up) ? 1 : 0) - (t.Down || c.IsKeyDown(Keys.Down) ? 1 : 0);
				if (ax != 0 || az != 0)
					_but += (new Vector3(-MathF.Sin(_lacet), 0, -MathF.Cos(_lacet)) * az + new Vector3(MathF.Cos(_lacet), 0, -MathF.Sin(_lacet)) * ax) * _distance * 0.014f;
			}
			(_mx, _my) = (mx, my);
			int roue = PlayerInput.ScrollWheelDelta;
			if (roue != 0)
			{
				float d = Math.Clamp(_distanceV * MathF.Pow(0.84f, roue / 120f), 65f, 620f);
				if (Sous(mx, my) is { } p)
					_but += new Vector3(p.X - _but.X, 0, p.Z - _but.Z) * (1f - d / _distanceV);
				_distanceV = d;
				PlayerInput.ScrollWheelDelta = 0;
			}
		}

		// ---- Prendre et rendre des terrains, pour le chef de la faction ----

		public static bool Terrains;
		private static float _bouge;
		private static bool _attendre; // le clic qui a ouvert la carte ne doit pas y prendre un terrain
		private static bool _surBouton;
		private static (int cx, int cz)? _case;
		private static (int, int)? _aRendre;
		private static uint _quandRendre;
		public static Point? Essai; // le banc d'essai vise un point de l'écran
		private static Faction Chefferie => Factions.Mienne is { } f && f.Chef == Identite.Moi ? f : null;

		public static void Cliquer()
		{
			if (!Terrains || _case is not { } c || Chefferie is not { } f) return;
			if (f.Terres.Contains(Factions.Cle(c.cx, c.cz)))
			{
				if (_aRendre != c || Main.GameUpdateCount - _quandRendre > 180) { (_aRendre, _quandRendre) = (c, Main.GameUpdateCount); return; }
				_aRendre = null;
				Factions.Demander("unclaim", $"{c.cx} {c.cz}");
			}
			else if (Factions.Refus(f, c.cx, c.cz) is { } non) Jeu.Dire(non, Jeu.Rouge);
			else Factions.Demander("claim", $"{c.cx} {c.cz}");
			Terraria.Audio.SoundEngine.PlaySound(Terraria.ID.SoundID.MenuTick);
		}

		// La case de 16 blocs sous un pixel : on descend le long du regard jusqu'au vrai relief.
		private static (int, int)? CaseSous(float mx, float my)
		{
			var v = new Viewport(0, 0, Main.screenWidth, Main.screenHeight);
			Vector3 a = v.Unproject(new Vector3(mx, my, 0f), _proj, _vue, Matrix.Identity), d = Vector3.Normalize(v.Unproject(new Vector3(mx, my, 1f), _proj, _vue, Matrix.Identity) - a);
			if (d.Y > -0.02f) return null;
			float t = MathF.Max(0f, (_base0 + 60 - a.Y) / d.Y);
			for (int i = 0; i < 900; i++, t += 1f)
			{
				Vector3 p = a + d * t;
				int x = (int)MathF.Floor(p.X), z = (int)MathF.Floor(p.Z);
				if (_memoire.TryCell(x, z, out int _, out int h, out int e) && h < _base0 + 60 && p.Y <= h + e + 1) return (x >> 4, z >> 4);
				if (p.Y < _base0 - 40) return null;
			}
			return null;
		}

		// Hauteur du sol, sans les arbres : la médiane de quelques points autour.
		private static readonly float[] _sols = new float[5];
		private static float Relief(int x, int z)
		{
			int n = 0;
			foreach (var (dx, dz) in new[] { (0, 0), (4, 0), (-4, 0), (0, 4), (0, -4) })
				if (_memoire.TryCell(x + dx, z + dz, out int b, out int h, out int e) && !Arbre(b) && h < _base0 + 60 && h > _base0 - 30) _sols[n++] = h + e + 1.2f;
			if (n == 0) return _centre.Y + 1f;
			Array.Sort(_sols, 0, n);
			return _sols[n / 2];
		}

		// Voile de couleur sur une case, en bandes qui suivent le terrain.
		private static void Voile(SpriteBatch sb, int cx, int cz, Color c)
		{
			Vector2? E(int x, int z)
			{
				Vector4 q = Vector4.Transform(new Vector4(x, Relief(x, z), z, 1f), _vue * _proj);
				return q.W < 1f ? null : new Vector2((q.X / q.W * 0.5f + 0.5f) * Main.screenWidth, (0.5f - q.Y / q.W * 0.5f) * Main.screenHeight);
			}
			int x0 = cx * 16, z0 = cz * 16;
			if (E(x0, z0) is not { } a || E(x0 + 16, z0) is not { } b || E(x0, z0 + 16) is not { } d || E(x0 + 16, z0 + 16) is not { } e) return;
			const int bandes = 24;
			for (int i = 0; i < bandes; i++)
			{
				float t = (i + 0.5f) / bandes;
				Vector2 g = Vector2.Lerp(a, d, t), h = Vector2.Lerp(b, e, t), s = h - g, pas = (d - a + e - b) / (2f * bandes);
				if (s.LengthSquared() < 1f) continue;
				Trait(sb, g, h, c, Math.Abs(s.X * pas.Y - s.Y * pas.X) / s.Length());
			}
		}

		private static void Trait(SpriteBatch sb, Vector2 a, Vector2 b, Color c, float l)
		{
			Vector2 d = b - a;
			sb.Draw(Terraria.GameContent.TextureAssets.MagicPixel.Value, a, new Rectangle(0, 0, 1, 1), c, MathF.Atan2(d.Y, d.X), new Vector2(0f, 0.5f), new Vector2(d.Length() + 1f, l), SpriteEffects.None, 0f);
		}

		private static void Tour(SpriteBatch sb, int cx, int cz, Color c, float l)
		{
			Vector2? avant = null;
			for (int i = 0; i <= 64; i += 2)
			{
				int k = i % 64, m = k % 16, x = cx * 16 + (k < 16 ? m : k < 32 ? 16 : k < 48 ? 16 - m : 0), z = cz * 16 + (k < 16 ? 0 : k < 32 ? m : k < 48 ? 16 : 16 - m);
				Vector4 q = Vector4.Transform(new Vector4(x, Relief(x, z), z, 1f), _vue * _proj);
				if (q.W < 1f) { avant = null; continue; }
				var e = new Vector2((q.X / q.W * 0.5f + 0.5f) * Main.screenWidth, (0.5f - q.Y / q.W * 0.5f) * Main.screenHeight);
				if (avant is { } p) Trait(sb, p, e, c, l);
				avant = e;
			}
		}

		private static void DessinerTerrains(SpriteBatch sb, Faction f)
		{
			foreach (long k in f.Terres)
			{
				var (a, b) = Factions.DeCle(k);
				Voile(sb, a, b, f.Couleur * 0.35f);
				Tour(sb, a, b, f.Couleur, 3f);
			}
			// Les cases libres autour du territoire, en vert pâle.
			if (f.Terres.Count > 0 && f.Terres.Count < f.Limite)
				foreach (long k in f.Terres.SelectMany(k => { var (a, b) = Factions.DeCle(k); return Factions.Voisins.Select(v => Factions.Cle(a + v.Item1, b + v.Item2)); }).Distinct().Take(60))
				{
					var (a, b) = Factions.DeCle(k);
					if (Factions.Refus(f, a, b) == null) Tour(sb, a, b, Jeu.Vert * 0.6f, 2f);
				}
			_dit = null;
			var souris = Essai ?? new Point(Main.mouseX, Main.mouseY);
			_case = _surBouton && Essai == null ? null : CaseSous(souris.X, souris.Y);
			if (_case is not { } c) return;
			bool anous = f.Terres.Contains(Factions.Cle(c.cx, c.cz));
			string non = anous ? null : Factions.Refus(f, c.cx, c.cz);
			if (non == null && !anous && f.Terres.Count == 0)
			{
				var (x, _, z) = Jeu.Bloc(Jeu.Pos);
				if (Math.Max(Math.Abs(c.cx - (x >> 4)), Math.Abs(c.cz - (z >> 4))) > Factions.PremierTerrain) non = "Ton premier terrain doit être près de toi.";
			}
			Color t = anous ? Jeu.Or : non == null ? Jeu.Vert : Jeu.Rouge;
			Voile(sb, c.cx, c.cz, t * 0.3f);
			Tour(sb, c.cx, c.cz, Dessin.Bord * 0.8f, 7f);
			Tour(sb, c.cx, c.cz, t, 4f);
			_dit = anous ? _aRendre == c && Main.GameUpdateCount - _quandRendre <= 180 ? "Reclique pour rendre ce terrain" : "À vous. Clic : rendre" : non ?? "Clic : prendre ce terrain";
			(_ditCouleur, _ditOu) = (t, souris);
		}

		private static string _dit;
		private static Color _ditCouleur;
		private static Point _ditOu;

		private static void Bulle(SpriteBatch sb)
		{
			if (_dit == null) return;
			int l = (int)Dessin.Large(_dit, 0.9f) + 24;
			var r = new Rectangle(Math.Clamp(_ditOu.X + 18, 8, Main.screenWidth - l - 8), Math.Clamp(_ditOu.Y + 22, 60, Main.screenHeight - 90), l, 30);
			Dessin.Rond(sb, r, Dessin.Bord * 0.92f);
			Dessin.Texte(sb, _dit, r.X + 12, r.Y + 5, _ditCouleur, 0.9f);
		}

		// On ne peut pas partir loin de ce qui a été exploré.
		private static void Glisser()
		{
			(int x, int z)? pres = null;
			float mieux = float.MaxValue;
			foreach (var ((mx, mz), m) in _morceaux)
				if (m.N > 0)
				{
					float dx = MathF.Max(0f, MathF.Abs(_but.X - (mx + 0.5f) * T) - T * 0.5f), dz = MathF.Max(0f, MathF.Abs(_but.Z - (mz + 0.5f) * T) - T * 0.5f), d = dx * dx + dz * dz;
					if (d < mieux) (mieux, pres) = (d, (mx, mz));
				}
			if (pres is { } q && mieux > 1f)
			{
				_but.X = Math.Clamp(_but.X, q.x * T, (q.x + 1) * T);
				_but.Z = Math.Clamp(_but.Z, q.z * T, (q.z + 1) * T);
			}
			_centre.X = MathHelper.Lerp(_centre.X, _but.X, 0.25f);
			_centre.Z = MathHelper.Lerp(_centre.Z, _but.Z, 0.25f);
			_lacet = MathHelper.Lerp(_lacet, _lacetV, 0.35f);
			_tangage = MathHelper.Lerp(_tangage, _tangageV, 0.35f);
			_distance = MathHelper.Lerp(_distance, _distanceV, 0.25f);
			// Hauteur : la moyenne du terrain autour, sans suivre chaque arbre ni chaque falaise.
			if (_tient && _base != int.MinValue)
				return;
			long somme = 0;
			int n = 0;
			for (int x = -48; x <= 48; x += 12)
				for (int z = -48; z <= 48; z += 12)
					if (_memoire.TryCell((int)_centre.X + x, (int)_centre.Z + z, out int _, out int y, out int e) && y < _base0 + 60)
					{
						somme += y + e;
						n++;
					}
			if (n == 0)
				return;
			float h = somme / (float)n + 1f;
			_centre.Y = _base == int.MinValue ? h : MathHelper.Lerp(_centre.Y, h, 0.08f);
			_base = (int)h;
		}

		private static int _base0; // hauteur ordinaire du sol : au-delà, on est peut-être sur une île volante

		private static void Sol()
		{
			var l = new List<int>();
			for (int x = -220; x <= 220; x += 20)
				for (int z = -220; z <= 220; z += 20)
					if (_memoire.TryCell((int)_centre.X + x, (int)_centre.Z + z, out int _, out int y, out int _))
						l.Add(y);
			l.Sort();
			int m = l.Count > 0 ? l[l.Count / 3] : 90;
			_base0 = Etat.ZoneExiste ? Math.Min(m, Etat.Sol + 40) : m;
			foreach (Morceau q in _morceaux.Values) q.Version = -1;
		}

		private static bool Preparer()
		{
			object carte = typeof(VoxelMapSystem).GetField("_map", Jeu.Tout).GetValue(null);
			if (carte == null)
				return false;
			var m = (MapMemory)carte.GetType().GetProperty("Memory", Jeu.Tout).GetValue(carte);
			if (Jeu.Lire(carte, "_colours") is not MapColours c)
				return false;
			if (m != _memoire)
			{
				Vider();
				_memoire = m;
			}
			if (_source != c)
				(_source, _haut, _feuilles, _eau) = (c, c.Top.Select(Doux).ToArray(), c.Leaves.Select(Doux).ToArray(), Doux(c.Water));
			return true;
		}

		private static void Rendre(GameTime _)
		{
			if (Fenetres.Ouverte != Fenetres.Sorte.Carte || !Jeu.Pret || Main.gameMenu || !Preparer())
				return;
			GraphicsDevice g = Main.instance.GraphicsDevice;
			int l = g.PresentationParameters.BackBufferWidth, h = g.PresentationParameters.BackBufferHeight;
			if (_image == null || _image.IsDisposed || _image.Width != l || _image.Height != h)
			{
				_image?.Dispose();
				_image = new RenderTarget2D(g, l, h, false, SurfaceFormat.Color, DepthFormat.Depth24);
			}
			_effet ??= new BasicEffect(g) { VertexColorEnabled = true, LightingEnabled = false, TextureEnabled = false };

			if (_base == int.MinValue)
				Sol();
			Glisser();
			int cx = (int)MathF.Floor(_centre.X / T), cz = (int)MathF.Floor(_centre.Z / T);
			Construire(g, cx, cz);

			var regard = new Vector3(MathF.Sin(_lacet) * MathF.Cos(_tangage), MathF.Sin(_tangage), MathF.Cos(_lacet) * MathF.Cos(_tangage));
			_vue = Matrix.CreateLookAt(_centre + regard * _distance, _centre, Vector3.Up);
			_proj = Matrix.CreatePerspectiveFieldOfView(0.6f, l / (float)h, 4f, 4000f);
			RenderTargetBinding[] avant = g.GetRenderTargets();
			g.SetRenderTarget(_image);
			g.Clear(Color.Transparent);
			g.DepthStencilState = DepthStencilState.Default;
			g.RasterizerState = RasterizerState.CullNone;
			g.BlendState = BlendState.Opaque;
			(_effet.World, _effet.View, _effet.Projection) = (Matrix.Identity, _vue, _proj);
			foreach (var ((mx, mz), m) in _morceaux)
			{
				if (m.N == 0 || Math.Abs(mx - cx) > R || Math.Abs(mz - cz) > R)
					continue;
				_effet.World = Matrix.CreateTranslation(mx * T, 0, mz * T);
				_effet.CurrentTechnique.Passes[0].Apply();
				g.SetVertexBuffer(m.V);
				g.Indices = m.I;
				g.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, m.V.VertexCount, 0, m.N);
			}
			g.SetRenderTargets(avant);
		}

		// Quelques morceaux par image, du plus proche au plus loin ; les anciens sont repris de temps en temps.
		private static void Construire(GraphicsDevice g, int cx, int cz)
		{
			var temps = System.Diagnostics.Stopwatch.StartNew();
			for (int tx = (cx - R) * T >> 8; tx <= (cx + R) * T >> 8; tx++) // ce qui a été exploré avant est rangé sur le disque
				for (int tz = (cz - R) * T >> 8; tz <= (cz + R) * T >> 8; tz++)
					if (_memoire.NeedsReading(tx, tz))
					{
						_memoire.Get(tx, tz, false);
						if (temps.Elapsed.TotalMilliseconds > 6)
							return;
					}
			for (int d = 0; d <= R; d++)
				for (int a = -d; a <= d; a++)
					for (int b = -d; b <= d; b++)
					{
						if (Math.Max(Math.Abs(a), Math.Abs(b)) != d)
							continue;
						var k = (cx + a, cz + b);
						if (!_morceaux.TryGetValue(k, out Morceau m))
							_morceaux[k] = m = new Morceau { Version = -1 };
						bool change = m.Version != Factions.Version || m.Etat != _memoire.Changes && Main.GameUpdateCount - m.Fait > 120;
						int pas = d > 10 ? 4 : d > 6 && _distance > 170f ? 2 : 1; // de loin, moins de détail
						if (!change && m.Pas <= pas)
							continue;
						if (change && m.Pas != pas && m.N > 0 && m.Pas < pas) pas = m.Pas;
						m.Pas = pas;
						Batir(g, m, k.Item1, k.Item2, pas);
						(m.Version, m.Etat, m.Fait) = (Factions.Version, _memoire.Changes, Main.GameUpdateCount);
						if (temps.Elapsed.TotalMilliseconds > 6)
							return;
					}
			if (_morceaux.Count > 1600)
				foreach (var k in _morceaux.Keys.Where(k => Math.Abs(k.Item1 - cx) > R + 3 || Math.Abs(k.Item2 - cz) > R + 3).ToList())
				{
					_morceaux[k].Jeter();
					_morceaux.Remove(k);
				}
		}

		private static bool Arbre(int b) => b < 256 && Blocks.Cutout[b] == 2;

		private static void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color t)
		{
			int n = _v.Count;
			_v.Add(new(a, t)); _v.Add(new(b, t)); _v.Add(new(c, t)); _v.Add(new(d, t));
			_i.Add(n); _i.Add(n + 1); _i.Add(n + 2); _i.Add(n); _i.Add(n + 2); _i.Add(n + 3);
		}

		private static void Boite(float x0, float y0, float z0, float x1, float y1, float z1, Color c)
		{
			Face(new(x0, y1, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y1, z1), c);
			Face(new(x0, y0, z1), new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1), Fonce(c, 0.84f));
			Face(new(x0, y0, z0), new(x1, y0, z0), new(x1, y1, z0), new(x0, y1, z0), Fonce(c, 0.72f));
			Face(new(x1, y0, z0), new(x1, y0, z1), new(x1, y1, z1), new(x1, y1, z0), Fonce(c, 0.78f));
			Face(new(x0, y0, z0), new(x0, y0, z1), new(x0, y1, z1), new(x0, y1, z0), Fonce(c, 0.66f));
		}

		private static Color Fonce(Color c, float k) => new((int)Math.Min(255, c.R * k), (int)Math.Min(255, c.G * k), (int)Math.Min(255, c.B * k));

		private static readonly Color Terre = new(128, 92, 66), Roche = new(104, 106, 118);

		private struct Lu
		{
			public bool La, Ile, SolConnu;
			public int Bloc, Y, Eau; // le terrain ordinaire
			public int BlocI, YI, Dessous; // l'île volante au-dessus, s'il y en a une
		}

		private static readonly Dictionary<(int, int), (int dessous, int bloc, int y)> _iles = new(); // dessous = int.MinValue : pas une île
		private static readonly Queue<(int x, int z)> _file = new();
		private static readonly (int x, int z)[] Autour = { (1, 0), (-1, 0), (0, 1), (0, -1) };

		// La mémoire de la carte ne garde que le bloc le plus haut. Sous une île volante, on cherche son dessous et le vrai sol.
		private static Lu LireCase(VoxelWorld w, int x, int z)
		{
			var c = new Lu();
			if (!_memoire.TryCell(x, z, out c.Bloc, out c.Y, out c.Eau))
				return c;
			c.La = c.SolConnu = true;
			if (c.Y < _base0 - 30) // gouffre : on le montre sombre et peu profond, sinon son bord devient un grand pilier
				(c.Y, c.Eau) = (_base0 - 30, 0);
			if (c.Y < _base0 + 25)
				return c;
			if (!_iles.TryGetValue((x, z), out var f))
			{
				Chercher(w, x, z);
				if (!_iles.TryGetValue((x, z), out f))
					return c;
			}
			if (f.dessous == int.MinValue)
				return c;
			(c.Ile, c.BlocI, c.YI, c.Dessous) = (true, c.Bloc, c.Y, Math.Min(f.dessous, c.Y));
			(c.Bloc, c.Y, c.Eau) = (f.bloc, f.y, 0);
			return c;
		}

		// On suit le terrain de proche en proche. S'il redescend doucement jusqu'au sol, c'est une montagne. S'il s'arrête net tout autour, c'est une île.
		private static void Chercher(VoxelWorld w, int x0, int z0)
		{
			var vus = new Dictionary<(int, int), int>();
			_file.Clear();
			bool arbre0 = _memoire.TryCell(x0, z0, out int b0, out int y0, out int _) && Arbre(b0);
			if (arbre0) // un arbre : on part du sol à côté
			{
				bool trouve = false;
				for (int r = 1; r <= 3 && !trouve; r++)
					foreach (var (dx, dz) in Autour)
						if (_memoire.TryCell(x0 + dx * r, z0 + dz * r, out int b, out int y, out int _) && !Arbre(b) && y > _base0 + 25)
						{
							if (_iles.TryGetValue((x0 + dx * r, z0 + dz * r), out var deja))
							{
								_iles[(x0, z0)] = deja;
								return;
							}
							_file.Enqueue((x0 + dx * r, z0 + dz * r));
							vus[(x0 + dx * r, z0 + dz * r)] = y;
							trouve = true;
							break;
						}
				if (!trouve)
				{
					_iles[(x0, z0)] = (int.MinValue, 0, 0);
					return;
				}
			}
			else
			{
				_file.Enqueue((x0, z0));
				vus[(x0, z0)] = y0;
			}
			int chutes = 0, solY = 0, solBloc = 0;
			bool montagne = false;
			while (_file.Count > 0 && vus.Count < 9000)
			{
				var (x, z) = _file.Dequeue();
				int y = vus[(x, z)];
				if (y < _base0 + 15)
				{
					montagne = true;
					break;
				}
				foreach (var (dx, dz) in Autour)
				{
					int nx = x + dx, nz = z + dz;
					if (vus.ContainsKey((nx, nz)) || !_memoire.TryCell(nx, nz, out int b, out int ny, out int _))
						continue;
					if (Arbre(b)) // on saute par-dessus les troncs
					{
						(nx, nz) = (nx + dx, nz + dz);
						if (vus.ContainsKey((nx, nz)) || !_memoire.TryCell(nx, nz, out b, out ny, out int _) || Arbre(b))
							continue;
					}
					if (Math.Abs(ny - y) <= 5)
					{
						vus[(nx, nz)] = ny;
						_file.Enqueue((nx, nz));
					}
					else if (ny < y - 12)
					{
						chutes++;
						solY += Math.Max(ny, _base0 - 30);
						solBloc = b;
					}
				}
			}
			montagne |= chutes == 0 || chutes < 6 && vus.Values.Max() < _base0 + 60;
			int sy = chutes > 0 ? solY / chutes : _base0;
			foreach (var ((x, z), y) in vus)
			{
				if (montagne)
				{
					_iles[(x, z)] = (int.MinValue, 0, 0);
					continue;
				}
				if (w.IsLoaded(x, z))
				{
					int vide = 0, bas = y;
					for (; bas > _base0 - 20 && vide < 8; bas--)
						vide = w.GetBlock(x, bas, z) == 0 ? vide + 1 : 0;
					if (vide >= 8)
					{
						int sol = bas;
						while (sol > _base0 - 30 && w.GetBlock(x, sol, z) == 0) sol--;
						int bl = w.GetBlock(x, sol, z);
						_iles[(x, z)] = (bas + 9, bl == 0 ? solBloc : bl, sol);
						continue;
					}
				}
				// Pas chargé : plus épais au milieu qu'au bord.
				int e = 0;
				while (e < 5 && vus.ContainsKey((x + e + 1, z)) && vus.ContainsKey((x - e - 1, z)) && vus.ContainsKey((x, z + e + 1)) && vus.ContainsKey((x, z - e - 1))) e++;
				_iles[(x, z)] = (y - 3 - e * 2, solBloc, sy);
			}
			if (arbre0)
				_iles[(x0, z0)] = _iles.TryGetValue(vus.Keys.First(), out var v) ? v : (int.MinValue, 0, 0);
		}

		private static void Batir(GraphicsDevice g, Morceau m, int mx, int mz, int pas)
		{
			_v.Clear();
			_i.Clear();
			VoxelWorld w = Jeu.G.World;
			int ox = mx * T, oz = mz * T, n = T / pas;
			var cases = new Lu[(n + 2) * (n + 2)];
			for (int z = -1; z <= n; z++)
				for (int x = -1; x <= n; x++)
					cases[x + 1 + (z + 1) * (n + 2)] = LireCase(w, ox + x * pas, oz + z * pas);
			for (int z = 0; z < n; z++)
				for (int x = 0; x < n; x++)
				{
					ref Lu c = ref cases[x + 1 + (z + 1) * (n + 2)];
					if (!c.La)
						continue;
					int X = ox + x * pas, Z = oz + z * pas;
					uint alea = (uint)(X * 73856093 ^ Z * 19349663);
					float grain = 0.97f + (alea >> 7) % 7 * 0.01f;
					bool charge = w.IsLoaded(X, Z);
					if (c.SolConnu)
						Colonne(w, cases, n, x, z, pas, X, Z, c.Bloc, c.Y, c.Eau, int.MinValue, grain, alea, charge, true);
					if (c.Ile)
						Colonne(w, cases, n, x, z, pas, X, Z, c.BlocI, c.YI, 0, c.Dessous, grain, alea, charge, false);
				}
			m.Jeter();
			m.N = _i.Count / 3;
			if (m.N == 0)
				return;
			m.V = new VertexBuffer(g, VertexPositionColor.VertexDeclaration, _v.Count, BufferUsage.WriteOnly);
			m.V.SetData(_v.ToArray());
			m.I = new IndexBuffer(g, IndexElementSize.ThirtyTwoBits, _i.Count, BufferUsage.WriteOnly);
			m.I.SetData(_i.ToArray());
		}

		// Une colonne : le dessus, l'eau, les côtés visibles et l'arbre. « dessous » borne les îles, qui flottent.
		private static void Colonne(VoxelWorld w, Lu[] cases, int n, int cx, int cz, int pas, int X, int Z, int bloc, int y, int eau, int dessous, float grain, uint alea, bool charge, bool sol)
		{
			float x = cx * pas, z = cz * pas, x1 = x + pas, z1 = z + pas;
			bool arbre = Arbre(bloc);
			Color t = arbre ? new Color(110, 78, 54) : _haut[bloc & 0xFF];
			float lum = grain * (1f + Math.Clamp((y - _base0) / 90f, -0.12f, 0.14f));
			if (sol)
			{
				Faction f = Factions.Ici(X, Z);
				bool spawn = Etat.Contient(X, Z);
				if (f != null || spawn)
				{
					bool bord = f != null ? Factions.Ici(X + pas, Z) != f || Factions.Ici(X - pas, Z) != f || Factions.Ici(X, Z + pas) != f || Factions.Ici(X, Z - pas) != f
						: !Etat.Contient(X + pas, Z) || !Etat.Contient(X - pas, Z) || !Etat.Contient(X, Z + pas) || !Etat.Contient(X, Z - pas);
					t = Color.Lerp(t, f?.Couleur ?? Jeu.Or, bord ? 0.9f : f != null ? 0.38f : 0f);
				}
			}
			int haut = y + 1;
			if (eau > 0)
			{
				float s = haut + eau - 0.2f;
				Face(new(x, s, z), new(x1, s, z), new(x1, s, z1), new(x, s, z1), Fonce(Color.Lerp(_eau, t, eau < 2 ? 0.35f : 0.08f), 1.1f - Math.Min(eau, 10) * 0.05f));
			}
			else
				Face(new(x, haut, z), new(x1, haut, z), new(x1, haut, z1), new(x, haut, z1), Fonce(t, lum));
			if (!sol)
				Face(new(x, dessous, z), new(x1, dessous, z), new(x1, dessous, z1), new(x, dessous, z1), Fonce(Roche, 0.6f));
			for (int c = 0; c < 4; c++)
			{
				Lu v = cases[cx + 1 + (c == 0 ? 1 : c == 1 ? -1 : 0) + (cz + 1 + (c == 2 ? 1 : c == 3 ? -1 : 0)) * (n + 2)];
				bool la = v.La && (sol ? v.SolConnu : v.Ile);
				int ny = sol ? v.Y : v.YI, ne = sol ? v.Eau : 0;
				// Au bord de l'inconnu, une petite tranche de terre, pas un mur jusqu'en bas.
				int bas = la ? ny + 1 : sol ? v.La ? haut : haut - 6 : dessous;
				if (!sol) bas = Math.Max(la ? Math.Max(bas, dessous) : dessous, dessous);
				float ombre = c == 0 ? 0.8f : c == 1 ? 0.68f : c == 2 ? 0.86f : 0.74f;
				if (eau > 0 && (!la && !v.La || la && ny + ne < y + eau))
					Cote(x, z, pas, c, la ? Math.Max(haut, ny + 1 + ne) : haut, haut + eau - 0.2f, Fonce(_eau, ombre * 0.9f));
				for (int yy = haut; yy > bas;)
				{
					Color q = Matiere(w, X, yy - 1, Z, y, t, charge, arbre);
					int fin = yy - 1;
					while (fin > bas && Matiere(w, X, fin - 1, Z, y, t, charge, arbre) == q) fin--;
					Cote(x, z, pas, c, fin, yy, Fonce(q, ombre * grain));
					yy = fin;
				}
			}
			if (!arbre || pas > 1 && (alea >> 5) % (uint)pas != 0)
				return;
			int sorte = Blocks.Kind[bloc];
			Color a = Fonce(_feuilles[Math.Min(sorte, _feuilles.Length - 1)], 0.94f + (alea >> 3) % 9 * 0.02f);
			float r = Math.Clamp(MapPainter.TreeReach(sorte), 1.5f, 3f);
			Boite(x + 0.5f - r, haut - 2, z + 0.5f - r, x + 0.5f + r, haut + 1, z + 0.5f + r, a);
			Boite(x + 1f - r, haut + 1, z + 1f - r, x + r, haut + 2.5f, z + r, Fonce(a, 1.1f));
		}

		private static Color Matiere(VoxelWorld w, int x, int y, int z, int haut, Color sol, bool charge, bool arbre)
		{
			if (y == haut && !arbre)
				return sol;
			if (charge && y > haut - 24)
			{
				byte b = w.GetBlock(x, y, z);
				if (b != 0 && b != 7)
					return _haut[b];
			}
			return arbre ? sol : haut - y < 5 ? Terre : Roche;
		}

		private static void Cote(float x, float z, int p, int c, float bas, float haut, Color t)
		{
			if (haut <= bas)
				return;
			switch (c)
			{
				case 0: Face(new(x + p, bas, z), new(x + p, bas, z + p), new(x + p, haut, z + p), new(x + p, haut, z), t); break;
				case 1: Face(new(x, bas, z), new(x, bas, z + p), new(x, haut, z + p), new(x, haut, z), t); break;
				case 2: Face(new(x, bas, z + p), new(x + p, bas, z + p), new(x + p, haut, z + p), new(x, haut, z + p), t); break;
				default: Face(new(x, bas, z), new(x + p, bas, z), new(x + p, haut, z), new(x, haut, z), t); break;
			}
		}

		// ---- Dessin ----

		private static bool Ecran2D(Vector3 p, out Vector2 e)
		{
			Vector4 c = Vector4.Transform(new Vector4(p, 1f), _vue * _proj);
			e = new Vector2((c.X / c.W * 0.5f + 0.5f) * Main.screenWidth, (0.5f - c.Y / c.W * 0.5f) * Main.screenHeight);
			return c.W > 1f && e.X > 20 && e.Y > 60 && e.X < Main.screenWidth - 20 && e.Y < Main.screenHeight - 50;
		}

		private static void Etiquette(SpriteBatch sb, Vector3 p, string t, Color c, float k = 0.9f)
		{
			if (!Ecran2D(p, out Vector2 e))
				return;
			int l = (int)Dessin.Large(t, k) + 16;
			var r = new Rectangle((int)e.X - l / 2, (int)e.Y - 40, l, 26);
			Dessin.Rond(sb, r, Dessin.Bord * 0.85f);
			Dessin.Texte(sb, t, r.Center.X, r.Y + 3, c, k, 0.5f);
			Dessin.Plein(sb, new Rectangle((int)e.X - 1, r.Bottom, 3, 12), Dessin.Bord * 0.85f);
		}

		public static void Dessiner(SpriteBatch sb)
		{
			Main.LocalPlayer.mouseInterface = true;
			Dessin.Plein(sb, new Rectangle(0, 0, Main.screenWidth, Main.screenHeight), new Color(24, 30, 66));
			for (int i = 0; i < 12; i++)
				Dessin.Plein(sb, new Rectangle(0, Main.screenHeight * i / 12, Main.screenWidth, Main.screenHeight / 12 + 1), new Color(74, 110, 190) * (0.32f * (1f - i / 12f)));
			if (_image == null || _memoire == null)
			{
				Dessin.Texte(sb, "La carte se prépare...", Main.screenWidth / 2, Main.screenHeight / 2, null, 1.2f, 0.5f);
				return;
			}
			sb.Draw(_image, new Rectangle(0, 0, Main.screenWidth, Main.screenHeight), Color.White);
			Faction chef = Chefferie;
			_surBouton = Main.mouseX > Main.screenWidth - 220 && Main.mouseY < (chef != null ? 150 : 100);
			if (chef == null) Terrains = false;
			else if (Terrains) DessinerTerrains(sb, chef);

			if (Etat.ZoneExiste)
				Etiquette(sb, new Vector3(Etat.X, Etat.Sol + 14, Etat.Z), "Spawn", Jeu.Or, 1f);
			foreach (Faction f in Factions.Toutes.Values.Where(f => f.Terres.Count > 0))
			{
				float sx = 0, sz = 0;
				foreach (long c in f.Terres) { var (a, b) = Factions.DeCle(c); sx += a * 16 + 8; sz += b * 16 + 8; }
				sx /= f.Terres.Count; sz /= f.Terres.Count;
				float y = _memoire.TryCell((int)sx, (int)sz, out int _, out int h, out int e) && h < _base0 + 60 ? h + e + 8 : _centre.Y + 8;
				Etiquette(sb, new Vector3(sx, y, sz), f.Nom, Color.Lerp(f.Couleur, Color.White, 0.35f), 1f);
			}
			foreach (var (nom, ou, c) in Voyages.Local.Reperes)
				Etiquette(sb, ou + new Vector3(0, 3, 0), nom, c);
			// Les ennemis n'apparaissent pas : on ne montre que soi et sa faction.
			Faction moi = Factions.Mienne;
			if (moi != null && NetGlue.Client?.Others != null)
				foreach (var (id, s) in NetGlue.Client.Others)
					if (Main.player[id].active && moi.Membres.ContainsValue(Main.player[id].name))
						Etiquette(sb, new Vector3(s.X, s.Y + 2, s.Z), Main.player[id].name, Color.White);
			Vector3 p = Jeu.Pos;
			if (Ecran2D(p + new Vector3(0, 2, 0), out Vector2 q))
			{
				Vector3 v = Jeu.G.Player.LookDirection;
				Ecran2D(p + new Vector3(v.X, 0, v.Z) * 8 + new Vector3(0, 2, 0), out Vector2 bout);
				Vector2 sens = (bout - q).SafeNormalize(-Vector2.UnitY);
				for (int i = 0; i < 9; i++)
					Dessin.Plein(sb, new Rectangle((int)(q.X + sens.X * (14 + i * 1.5f)) - (9 - i) / 2, (int)(q.Y + sens.Y * (14 + i * 1.5f)) - (9 - i) / 2, 9 - i, 9 - i), Jeu.Rouge);
				Dessin.Rond(sb, new Rectangle((int)q.X - 10, (int)q.Y - 10, 20, 20), Color.White);
				Dessin.Rond(sb, new Rectangle((int)q.X - 7, (int)q.Y - 7, 14, 14), Jeu.Rouge);
			}

			var titre = new Rectangle(16, 12, 300, 42);
			Dessin.Panneau(sb, titre);
			Dessin.Texte(sb, "Carte de Foueville", titre.X + 16, titre.Y + 9, Jeu.Or, 1.1f);
			string aide = Terrains ? $"Clic : prendre ou rendre un terrain     Glisser : déplacer     Clic droit : tourner     Molette : zoom     {Clavier.Touche("Foueville/CarteFoueville")} : fermer" : $"Glisser : déplacer     Clic droit : tourner     Molette : zoom     {Clavier.Avancer} : avancer     {Clavier.Touche("Foueville/CarteFoueville")} : fermer";
			var bas = new Rectangle((Main.screenWidth - (int)Dessin.Large(aide, 0.9f) - 36) / 2, Main.screenHeight - 46, (int)Dessin.Large(aide, 0.9f) + 36, 36);
			Dessin.Panneau(sb, bas);
			Dessin.Texte(sb, aide, bas.X + 18, bas.Y + 8, null, 0.9f);
			if (Dessin.Bouton(sb, new Rectangle(Main.screenWidth - 206, 14, 190, 38), "Revenir à moi", new Color(43, 55, 120)))
				_but = Jeu.Pos;
			if (Dessin.Bouton(sb, new Rectangle(Main.screenWidth - 206, 58, 190, 38), "Ajouter un repère", new Color(44, 122, 60)))
				MenuJeu.NouveauRepere();
			if (chef == null) return;
			if (Dessin.Bouton(sb, new Rectangle(Main.screenWidth - 206, 102, 190, 38), Terrains ? "Terminer" : "Prendre des terrains", Terrains ? new Color(150, 48, 52) : new Color(44, 122, 60)))
				(Terrains, _aRendre) = (!Terrains, null);
			if (Terrains) Bulle(sb);
			if (Terrains) Dessin.Texte(sb, $"Terrains : {chef.Terres.Count} sur {chef.Limite}", Main.screenWidth - 16, 148, Jeu.Or, 0.95f, 1f);
		}
	}
}
