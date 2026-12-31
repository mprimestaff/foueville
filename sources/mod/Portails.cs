using System;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MonoMod.Cil;
using Terraria;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Physics;
using TerraVoxel.Rendering;
using TerraVoxel.World;

namespace Foueville
{
	// Fusil à portails : on voit à travers. La scène est filmée depuis l'autre portail, puis collée dans l'ovale.
	public class Portails : ModSystem
	{
		private delegate void OrigDerriere(VoxelRenderer r, VoxelWorld w, in FrameView v);
		private delegate void HookDerriere(OrigDerriere orig, VoxelRenderer r, VoxelWorld w, in FrameView v);
		private delegate void OrigScene(VoxelRenderer r, VoxelWorld w, in FrameView v, float aspect);
		private delegate void HookScene(OrigScene orig, VoxelRenderer r, VoxelWorld w, in FrameView v, float aspect);
		private delegate void OrigVoir(VisibilitySearch s, VoxelWorld w, int x, int y, int z);

		private const int Tours = 40;
		public static bool Active = true;
		public static int Filmes;
		public static double Temps;
		public static string Defaut;
		private static readonly RenderTarget2D[] _films = new RenderTarget2D[2];
		private static readonly bool[] _pret = new bool[2];
		private static FieldInfo _derriere, _ombre, _panne;
		private static MethodInfo _debout;
		private static BasicEffect _effet;
		private static bool _tourne, _retro;
		private static Matrix _vue, _bob;
		private static Vector4 _plan;
		private static Vector4 _cadre;
		private static Vector3 _sortie;
		private static FrameView _principale;

		private static readonly Color[] Teintes = { new(70, 160, 255), new(255, 150, 45) };

		public override void Load()
		{
			if (Main.dedServ)
				return;
			_derriere = typeof(VoxelRenderer).GetField("_behind", Jeu.Tout);
			_panne = typeof(VoxelRenderer).GetField("BehindFailure", Jeu.Tout);
			_ombre = typeof(FrameView).GetField("SelfShade", Jeu.Tout);
			_debout = typeof(VoxelGame).GetMethod("StandingPose", Jeu.Tout, null, Type.EmptyTypes, null);
			Protection.Brancher(typeof(VoxelRenderer), "DrawBehind", (HookDerriere)Derriere, typeof(VoxelWorld), typeof(FrameView).MakeByRefType());
			Protection.Brancher(typeof(VoxelRenderer), "DrawScene", (HookScene)Scene, typeof(VoxelWorld), typeof(FrameView).MakeByRefType(), typeof(float));
			MonoModHooks.Modify(typeof(VoxelRenderer).GetMethod("DrawScene", Jeu.Tout), Camera);
			Protection.Brancher(typeof(VisibilitySearch), "Update", (Action<OrigVoir, VisibilitySearch, VoxelWorld, int, int, int>)((orig, s, w, x, y, z) =>
			{
				if (_tourne) (x, y, z) = Jeu.Bloc(_sortie);
				orig(s, w, x, y, z);
			}), typeof(VoxelWorld), typeof(int), typeof(int), typeof(int));
			Protection.Brancher(typeof(VoxelGame), "GateColour", (Func<Func<int, Color>, int, Color>)((orig, n) => Teintes[n & 1]), typeof(int));
			Protection.Brancher(typeof(VoxelGame), "AddGatesToScene", (Action<Action<VoxelGame, LineRenderer>, VoxelGame, LineRenderer>)((orig, g, l) => { if (!Active || Defaut != null) orig(g, l); }), typeof(LineRenderer));
		}

		public override void Unload()
		{
			RenderTarget2D a = _films[0], b = _films[1]; BasicEffect e = _effet;
			(_films[0], _films[1], _effet) = (null, null, null);
			Main.QueueMainThreadAction(() => { a?.Dispose(); b?.Dispose(); e?.Dispose(); });
		}

		// La caméra du mod est remplacée par la nôtre le temps du film.
		private static void Camera(ILContext il)
		{
			var c = new ILCursor(il);
			if (!c.TryGotoNext(MoveType.After, i => i.MatchCall(typeof(Matrix), "CreateLookAt")) ) { Defaut = "vue"; return; }
			c.EmitDelegate((Matrix m) => _tourne ? _vue : m);
			if (!c.TryGotoNext(MoveType.After, i => i.MatchCall(typeof(Matrix), "CreatePerspectiveFieldOfView"))) { Defaut = "projection"; return; }
			c.EmitDelegate((Matrix p) => _tourne ? Oblique(p) : p);
			if (!c.TryGotoNext(MoveType.After, i => i.MatchNewobj<BoundingFrustum>())) { Defaut = "cadre"; return; }
			c.EmitDelegate((BoundingFrustum f) => _tourne ? new BoundingFrustum(f.Matrix * Serrer()) : f);
		}

		// On ne garde que ce qui est devant le portail de sortie : sinon le mur sur lequel il est posé boucherait tout.
		private static Matrix Oblique(Matrix p)
		{
			Matrix inv = Matrix.Invert(p);
			Vector4 q = Vector4.Transform(new Vector4(MathF.Sign(_plan.X), MathF.Sign(_plan.Y), 1f, 1f), inv);
			float d = Vector4.Dot(_plan, q);
			if (MathF.Abs(d) < 1e-5f)
				return p;
			Vector4 c = _plan / d;
			(p.M13, p.M23, p.M33, p.M43) = (c.X, c.Y, c.Z, c.W);
			return p;
		}

		// Le terrain n'est trié que pour la partie de l'écran que couvre le portail.
		private static Matrix Serrer()
		{
			float cx = (_cadre.X + _cadre.Z) * 0.5f, cy = (_cadre.Y + _cadre.W) * 0.5f, sx = 2f / Math.Max(0.02f, _cadre.Z - _cadre.X), sy = 2f / Math.Max(0.02f, _cadre.W - _cadre.Y);
			Matrix m = Matrix.Identity;
			(m.M11, m.M22, m.M41, m.M42) = (sx, sy, -cx * sx, -cy * sy);
			return m;
		}

		private static Matrix Base(in PortalGate g, bool retourne)
		{
			Vector3 a = g.Across * (retourne ? -1f : 1f), h = g.Along, n = g.Normal * (retourne ? -1f : 1f);
			return new Matrix(a.X, a.Y, a.Z, 0, h.X, h.Y, h.Z, 0, n.X, n.Y, n.Z, 0, 0, 0, 0, 1);
		}

		private static void Derriere(OrigDerriere orig, VoxelRenderer r, VoxelWorld w, in FrameView v)
		{
			_retro = true;
			try { orig(r, w, in v); } finally { _retro = false; }
			_pret[0] = _pret[1] = false;
			VoxelGame g = Jeu.G;
			if (!Active || Defaut != null || g == null || g.World != w)
				return;
			Portals p = Portes(g);
			if (p == null || !p.BothOpen)
				return;
			long debut = System.Diagnostics.Stopwatch.GetTimestamp();
			object avant = _derriere.GetValue(r);
			try
			{
				PresentationParameters pp = Main.instance.GraphicsDevice.PresentationParameters;
				float ratio = pp.BackBufferWidth / (float)Math.Max(1, pp.BackBufferHeight);
				int h = Math.Clamp(pp.BackBufferHeight * v.ResolutionScale / 100, 360, 1080), l = (int)MathF.Round(h * ratio);
				Matrix regard = Matrix.CreateLookAt(Vector3.Zero, v.LookDirection, Vector3.Up);
				_bob = ViewBob.Create(v.WalkDistance, v.BobAmount, 1.5000001f) * (v.Upside ? Matrix.CreateRotationZ(MathF.PI) : Matrix.Identity);
				Matrix proj = Matrix.CreatePerspectiveFieldOfView(v.FieldOfView, ratio, 0.05f, 900f);
				_principale = v;
				for (int i = 0; i < 2; i++)
				{
					PortalGate a = p.Gates[i], b = p.Gates[1 - i];
					Vector3 d = v.Eye - a.Centre;
					if (Vector3.Dot(d, a.Normal) < 0.02f || d.Length() > 90f || !Cadrer(in a, v.Eye, regard * _bob * proj))
						continue;
					Matrix tour = Matrix.Transpose(Base(in a, false)) * Base(in b, true);
					FrameView q = v;
					q.BehindEye = b.Centre + Vector3.TransformNormal(d, tour);
					q.BehindLook = Vector3.Normalize(Vector3.TransformNormal(v.LookDirection, tour));
					q.BehindFieldOfView = v.FieldOfView;
					(q.BehindWidth, q.BehindHeight) = (l, h);
					q.Underwater = false;
					_vue = Matrix.Transpose(tour) * regard;
					Matrix vue = _vue * _bob;
					Vector3 n = Vector3.TransformNormal(b.Normal, vue), o = Vector3.Transform(b.Centre + b.Normal * 0.012f - q.BehindEye, vue);
					_plan = new Vector4(n, -Vector3.Dot(n, o));
					_sortie = b.Centre + b.Normal * 0.6f;
					_derriere.SetValue(r, _films[i]);
					_tourne = true;
					try { orig(r, w, in q); }
					finally { _tourne = false; _films[i] = (RenderTarget2D)_derriere.GetValue(r); }
					if (_panne?.GetValue(r) is Exception e)
					{
						_panne.SetValue(r, null);
						throw e;
					}
					_pret[i] = _films[i] != null;
					Filmes++;
				}
			}
			catch (Exception e)
			{
				Defaut = e.ToString();
				Foueville.Moi.Logger.Warn("Portails : on ne voit plus au travers. " + e);
			}
			finally { _derriere.SetValue(r, avant); }
			Temps += System.Diagnostics.Stopwatch.GetElapsedTime(debut).TotalMilliseconds;
		}

		private static FieldInfo _champ;
		private static Portals Portes(VoxelGame g) => (Portals)(_champ ??= typeof(VoxelGame).GetField("_portals", Jeu.Tout)).GetValue(g);

		private static void Scene(OrigScene orig, VoxelRenderer r, VoxelWorld w, in FrameView v, float aspect)
		{
			if (!_tourne)
			{
				if (v.PersonBox)
				{
					FrameView nue = v;
					nue.PersonBox = false; // pas de cadre jaune autour des habitants
					orig(r, w, in nue, aspect);
				}
				else
					orig(r, w, in v, aspect);
				return;
			}
			// Le rétroviseur du mod voit court et sans nous : le portail voit aussi loin que l'œil, et on s'y voit soi-même.
			FrameView q = v;
			(q.ViewRadius, q.LimitTerrain, q.BobAmount, q.Sky) = (_principale.ViewRadius, _principale.LimitTerrain, _principale.BobAmount, _principale.Sky);
			q.Self = _principale.Self ?? (_ombre?.GetValue(_principale) ?? _debout?.Invoke(Jeu.G, null)) as PlayerBody.Pose;
			orig(r, w, in q, aspect);
		}

		// ---- Dans la scène : l'ovale du portail, déjà projeté, qui montre le film au même endroit de l'écran.
		private static readonly Vector4[] _bouts = new Vector4[Tours * 2 + 8];
		private static readonly VertexPositionColorTexture[] _tri = new VertexPositionColorTexture[(Tours + 8) * 6];

		private static Vector3 Point(in PortalGate g, int i, float taille, float avance)
		{
			float a = i * MathF.Tau / Tours;
			return g.Centre + g.Normal * avance + g.Across * (MathF.Cos(a) * 0.56f * taille) + g.Along * (MathF.Sin(a) * 1.4f * taille);
		}

		private static bool Cadrer(in PortalGate g, Vector3 oeil, Matrix vp)
		{
			float x0 = 9f, x1 = -9f, y0 = 9f, y1 = -9f;
			bool coupe = false;
			for (int i = 0; i < Tours; i += 2)
			{
				Vector4 c = Vector4.Transform(new Vector4(Point(in g, i, 1f, 0f) - oeil, 1f), vp);
				if (c.W < 0.05f) { coupe = true; continue; }
				(x0, x1, y0, y1) = (Math.Min(x0, c.X / c.W), Math.Max(x1, c.X / c.W), Math.Min(y0, c.Y / c.W), Math.Max(y1, c.Y / c.W));
			}
			if (x1 < x0) return false;
			if (coupe) (x0, x1, y0, y1) = (-1f, 1f, -1f, 1f);
			_cadre = new Vector4(Math.Max(-1f, x0 - 0.03f), Math.Max(-1f, y0 - 0.03f), Math.Min(1f, x1 + 0.03f), Math.Min(1f, y1 + 0.03f));
			return _cadre.X < _cadre.Z && _cadre.Y < _cadre.W;
		}

		// Coupe un polygone au ras de l'œil, le projette et le range en triangles.
		private static int Ranger(int n, int k, Color c)
		{
			Span<Vector4> s = stackalloc Vector4[Tours + 8];
			int m = 0;
			const float pres = 0.03f;
			for (int i = 0; i < n; i++)
			{
				Vector4 a = _bouts[i], b = _bouts[(i + 1) % n];
				if (a.W >= pres) s[m++] = a;
				if (a.W >= pres != b.W >= pres) s[m++] = Vector4.Lerp(a, b, (pres - a.W) / (b.W - a.W));
			}
			VertexPositionColorTexture V(Vector4 q)
			{
				float x = q.X / q.W, y = q.Y / q.W;
				return new(new Vector3(x, y, MathHelper.Clamp(q.Z / q.W, 0f, 1f)), c, new Vector2(x * 0.5f + 0.5f, 0.5f - y * 0.5f));
			}
			for (int i = 1; i + 1 < m; i++)
				(_tri[k++], _tri[k++], _tri[k++]) = (V(s[0]), V(s[i]), V(s[i + 1]));
			return k;
		}

		internal static void Dessiner(Vector3 oeil, Matrix vue, Matrix proj, Vector3 jour)
		{
			if (_retro || !Active || Defaut != null || Jeu.G == null)
				return;
			Portals p = Portes(Jeu.G);
			if (p == null || !p.AnyOpen)
				return;
			GraphicsDevice g = Main.instance.GraphicsDevice;
			BlendState b0 = g.BlendState; DepthStencilState d0 = g.DepthStencilState; RasterizerState r0 = g.RasterizerState; SamplerState s0 = g.SamplerStates[0];
			_effet ??= new BasicEffect(g) { VertexColorEnabled = true, World = Matrix.Identity, View = Matrix.Identity, Projection = Matrix.Identity };
			(g.DepthStencilState, g.RasterizerState, g.SamplerStates[0]) = (DepthStencilState.Default, RasterizerState.CullNone, SamplerState.LinearClamp);
			Matrix vp = vue * proj;
			float temps = (float)(Main.GameUpdateCount % 100000) / 60f;
			try
			{
				for (int i = 0; i < 2; i++)
				{
					PortalGate q = p.Gates[i];
					if (!q.Open || Vector3.Dot(oeil - q.Centre, q.Normal) <= 0f)
						continue;
					bool film = !_tourne && _pret[i];
					Color t = Teintes[i];
					for (int j = 0; j < Tours; j++) _bouts[j] = Vector4.Transform(new Vector4(Point(in q, j, 1f, 0.02f) - oeil, 1f), vp);
					int n = Ranger(Tours, 0, film ? Color.White : new Color(t.R / 5, t.G / 5, t.B / 5));
					_effet.TextureEnabled = film;
					_effet.Texture = film ? _films[i] : null;
					g.BlendState = BlendState.Opaque;
					_effet.CurrentTechnique.Passes[0].Apply();
					if (n > 0) g.DrawUserPrimitives(PrimitiveType.TriangleList, _tri, 0, n / 3);
					// Le film n'a pas les lumières de HD Reshade : un voile clair le ramène aux couleurs du dehors.
					if (film && n > 0 && p.Gates[1 - i].Y > 60 && ModLoader.HasMod("Terraria3DHDReshade"))
					{
						var voile = new Color(new Vector4(0.62f * jour.X, 0.8f * jour.Y, 0.74f * jour.Z, 0.2f));
						for (int j = 0; j < n; j++) _tri[j].Color = voile;
						_effet.TextureEnabled = false;
						_effet.Texture = null;
						g.BlendState = BlendState.NonPremultiplied;
						g.DepthStencilState = DepthStencilState.DepthRead;
						_effet.CurrentTechnique.Passes[0].Apply();
						g.DrawUserPrimitives(PrimitiveType.TriangleList, _tri, 0, n / 3);
						g.DepthStencilState = DepthStencilState.Default;
					}
					// Le liseré : un anneau de la couleur du portail, qui ondule.
					_effet.TextureEnabled = false;
					_effet.Texture = null;
					for (int c = 0; c < 2; c++)
					{
						g.BlendState = c == 0 ? BlendState.Opaque : BlendState.Additive;
						for (int j = 0, k; j < Tours; j += Tours / 8)
						{
							n = 0;
							for (k = j; k < j + Tours / 8; k++)
							{
								float O(int z) => 0.022f * MathF.Sin(z * MathF.Tau / Tours * 5f + temps * 3f) + 0.014f * MathF.Sin(z * MathF.Tau / Tours * 9f - temps * 4.3f);
								float de = c == 0 ? 0.93f : 1.06f, a1 = c == 0 ? 1.07f + O(k) : 1.17f + 2f * O(k), a2 = c == 0 ? 1.07f + O(k + 1) : 1.17f + 2f * O(k + 1);
								(_bouts[0], _bouts[1], _bouts[2], _bouts[3]) = (Vector4.Transform(new Vector4(Point(in q, k, de, 0.028f) - oeil, 1f), vp), Vector4.Transform(new Vector4(Point(in q, k + 1, de, 0.028f) - oeil, 1f), vp),
									Vector4.Transform(new Vector4(Point(in q, k + 1, a2, 0.028f) - oeil, 1f), vp), Vector4.Transform(new Vector4(Point(in q, k, a1, 0.028f) - oeil, 1f), vp));
								n = Ranger(4, n, c == 0 ? t : t * 0.4f);
							}
							_effet.CurrentTechnique.Passes[0].Apply();
							if (n > 0) g.DrawUserPrimitives(PrimitiveType.TriangleList, _tri, 0, n / 3);
						}
					}
				}
			}
			finally { (g.BlendState, g.DepthStencilState, g.RasterizerState, g.SamplerStates[0]) = (b0, d0, r0, s0); g.Textures[0] = null; }
		}
	}

	// Un joueur marche 15 % moins vite qu'avec 3D Terraria tout seul. Les montures ne changent pas.
	public class Allure_ : ModSystem
	{
		public static float Part = 0.85f;
		public override void Load() => Protection.Brancher(typeof(GearBridge), "Read", (Func<Func<Player, MoveStats>, Player, MoveStats>)((orig, j) =>
		{
			MoveStats m = orig(j);
			if (!j.mount.Active) { m.Speed *= Part; m.BootSpeed *= Part; }
			return m;
		}), typeof(Player));
	}
}
