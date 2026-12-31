using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using SkiaSharp;

namespace FouevilleLauncher
{
	// L'intro MiniCorp, reprise trait pour trait de « Intro MiniCorp.html » : un bloc rebondit, éclate,
	// devient le chapeau, le nom sort, la barre se remplit, puis l'écran s'ouvre en forme de chapeau.
	public class Intro : Control
	{
		private record Lettre(float X, float W, string D, SKRect? Point) { public readonly SKPath P = SKPath.ParseSvgPathData(D); }
		private static readonly Lettre[] Lettres =
		{
			new(0.0f, 0.882f, "M66 0V700H311L432 90H450L571 700H816V0H688V603H670L550 0H332L212 603H194V0Z", null),
			new(0.872f, 0.266f, "M70 0V496H196V0Z", new SKRect(0.052f, 0.554f, 0.214f, 0.714f)),
			new(1.128f, 0.616f, "M70 0V496H194V431H212Q224 457 257.0 480.5Q290 504 357 504Q415 504 458.5 477.5Q502 451 526.0 404.5Q550 358 550 296V0H424V286Q424 342 396.5 370.0Q369 398 318 398Q260 398 228.0 359.5Q196 321 196 252V0Z", null),
			new(1.734f, 0.266f, "M70 0V496H196V0Z", new SKRect(0.052f, 0.554f, 0.214f, 0.714f)),
			new(1.99f, 0.644f, "M332 -14Q202 -14 126.0 58.5Q50 131 50 266V434Q50 569 126.0 641.5Q202 714 332 714Q461 714 531.5 643.5Q602 573 602 450V444H472V454Q472 516 437.5 556.0Q403 596 332 596Q262 596 222.0 553.0Q182 510 182 436V264Q182 191 222.0 147.5Q262 104 332 104Q403 104 437.5 144.5Q472 185 472 246V264H602V250Q602 127 531.5 56.5Q461 -14 332 -14Z", null),
			new(2.624f, 0.612f, "M306 -14Q232 -14 173.0 16.0Q114 46 80.0 103.0Q46 160 46 240V256Q46 336 80.0 393.0Q114 450 173.0 480.0Q232 510 306 510Q380 510 439.0 480.0Q498 450 532.0 393.0Q566 336 566 256V240Q566 160 532.0 103.0Q498 46 439.0 16.0Q380 -14 306 -14Z M306 98Q364 98 402.0 135.5Q440 173 440 243V253Q440 323 402.5 360.5Q365 398 306 398Q248 398 210.0 360.5Q172 323 172 253V243Q172 173 210.0 135.5Q248 98 306 98Z", null),
			new(3.226f, 0.396f, "M70 0V496H194V440H212Q223 470 248.5 484.0Q274 498 308 498H368V386H306Q258 386 227.0 360.5Q196 335 196 282V0Z", null),
			new(3.612f, 0.638f, "M70 -200V496H194V436H212Q229 465 265.0 487.5Q301 510 368 510Q428 510 479.0 480.5Q530 451 561.0 394.0Q592 337 592 256V240Q592 159 561.0 102.0Q530 45 479.0 15.5Q428 -14 368 -14Q323 -14 292.5 -3.5Q262 7 243.5 23.5Q225 40 214 57H196V-200Z M330 96Q389 96 427.5 133.5Q466 171 466 243V253Q466 325 427.0 362.5Q388 400 330 400Q272 400 233.0 362.5Q194 325 194 253V243Q194 171 233.0 133.5Q272 96 330 96Z", null)
		};
		private const string HAT = "M198.4,108.17c-1.15.04-8.35,1.18-8.73.97-.66-.38-4.93-12.13-5.87-14.05-9.74-20.01-29.31-37.23-52.27-38.69-40.49-2.59-77.06,24.82-78.68,65.35-.27,6.65.75,13.26.85,19.88-19.58,6.81-63.54,36.58-24.73,52.39,36.25,14.76,109.35-1.95,145.42-15.98,17.57-6.85,58.54-27.22,66.41-44.59,10.42-22.95-29.56-25.72-42.41-25.28Z";
		private const string IN = "M95.33,68c38.4-16.94,69.93-1.85,86.28,35.08.64,1.46,1.76,3.17,2.42,4.83,1.44,3.63,2.66,7.75,3.49,11.55.42,1.92.78,3.69,1.07,5.65.32,2.1,1.83,4.42.27,6.77-3.22,4.94-26.59,15.55-32.92,17.96-18.57,7.08-72.6,20.21-90.37,12.68-3.69-1.57-2.87-2.81-3.84-5.96-.7-2.24-.9-3.04-1.34-5.37-.78-4.06-1.45-8.26-1.88-12.37-.2-1.79-.42-3.21-.54-5.1-1.92-29.72,9.68-53.51,37.36-65.72ZM236.06,132c-4.59,9.99-30.16,25.73-40.14,30.94-39.66,20.72-112.05,38.4-155.69,29.24-35.43-7.44-21.07-25.56.73-38.79,1.61-.98,12.62-6.98,13.66-7.04.01,0,.03.01.04.03.01,0,.04.03.05.07.07.11.15.32.23.63.05.15.09.32.15.51.01.08.04.17.07.3.05.2.11.42.15.64.12.55.26,1.18.39,1.84.03.16.07.32.09.48.15.74.28,1.48.4,2.14.04.23.08.44.12.64.01.11.04.2.05.3.04.19.07.35.09.51.05.3.09.52.12.63,1.56,6.73.67,9.93,8.8,12.49,21.22,6.7,71.42-5.16,92.58-13.28,7.01-2.7,34.46-15.14,36.3-22.03,1.18-4.42-2.5-13.73-3.24-18.43,8.97-1.21,18.23-1.25,27.2.36,8.84,1.57,23.23,6.11,17.85,17.81Z";
		private const string B1 = "M188.59,125.12c-14.4,10.42-30.93,17.7-47.91,22.93-18.28,5.61-37.05,9.13-56.11,9.86-2.95-.03-5.92.05-8.88,0-4.7-.07-9.36-.36-13.97-1.34-.7-2.24-.9-3.04-1.34-5.37,2.39.68,4.93,1.1,7.4,1.34,33.16,3.26,85.44-9.52,113.61-28.58,2.08-1.41,3.91-3.25,6.12-4.49.42,1.92.78,3.69,1.07,5.65Z";
		private const string B2 = "M184.03,107.92c-19.58,12.34-42.53,20.23-64.99,25.72-19.5,4.77-40.51,8.57-60.53,5.18-.2-1.79-.42-3.21-.54-5.1,1.68.27,4.14.93,5.76,1.03,24.73,1.67,54.16-4.97,77.65-12.88,13.98-4.7,28.03-10.42,40.22-18.79.64,1.46,1.76,3.17,2.42,4.83Z";
		public static readonly SKPath Chapeau = SKPath.ParseSvgPathData(HAT), Cyan = SKPath.ParseSvgPathData(HAT + IN), Rose = SKPath.ParseSvgPathData(B1 + B2);
		public static readonly SKColor Nuit = SKColor.Parse("#0B0E17"), CY = SKColor.Parse("#37d5fc"), PK = SKColor.Parse("#e254fb"), WH = SKColor.Parse("#E6EAF2"), Vide = SKColor.Parse("#222A3D");
		private const float W = 1920, H = 1080, S = 2.75f, CX = 128, CY0 = 125, HX = 960, HY = 400, SOL = HY + (205 - CY0) * S, Q = 6, FS = 196, WX = 960 - 4.24f * FS / 2, WY = 812, BS = 16, BG = 8, BW = NB * (BS + BG) - BG, BY = 914, PI = MathF.PI;
		public const int NB = 24;
		private const float Sortie = 5.35f;

		private class Bloc { public float x, y, bx, by, r, d; public bool rose; }
		private static readonly List<Bloc> Blocs = Grille();

		private static float Cl(float x, float a = 0, float b = 1) => x < a ? a : x > b ? b : x;
		private static float Seg(float t, float a, float b) => Cl((t - a) / (b - a));
		private static float Mix(float a, float b, float k) => a + (b - a) * k;
		private static float Io(float k) => k < .5f ? 4 * k * k * k : 1 - MathF.Pow(-2 * k + 2, 3) / 2;
		private static float Out(float k) => 1 - MathF.Pow(1 - k, 3);
		private static float Back(float k) => 1 + 2.7f * MathF.Pow(k - 1, 3) + 1.7f * MathF.Pow(k - 1, 2);
		private static float Rnd(double i) { double x = Math.Sin(i * 127.1 + 11.7) * 43758.5453; return (float)(x - Math.Floor(x)); }
		private static float Sin(float x) => MathF.Sin(x);
		public static SKColor Entre(SKColor a, SKColor b, float k) => new((byte)Mix(a.Red, b.Red, k), (byte)Mix(a.Green, b.Green, k), (byte)Mix(a.Blue, b.Blue, k));

		private static List<Bloc> Grille()
		{
			var l = new List<Bloc>();
			for (float y = 52; y < 208; y += Q)
				for (float x = 10; x < 250; x += Q)
				{
					int n = 0, p = 0;
					for (int a = 0; a < 9; a++)
					{
						float u = x + (a % 3 + .5f) * Q / 3, v = y + (a / 3 + .5f) * Q / 3;
						if (Rose.Contains(u, v)) p++; else if (Cyan.Contains(u, v)) n++;
					}
					if (n + p >= 4) l.Add(new Bloc { x = x + Q / 2, y = y + Q / 2, rose = p > n });
				}
			for (int i = 0; i < l.Count; i++)
			{
				Bloc c = l[i];
				float a = -PI * (.04f + .92f * Rnd(i)), r = 220 + 520 * Rnd(i + 500);
				c.bx = HX + MathF.Cos(a) * r * 1.25f; c.by = SOL + Sin(a) * r; c.r = (Rnd(i + 900) - .5f) * 9; c.d = .34f * (c.x - 10) / 240 + .12f * Rnd(i + 77);
			}
			return l;
		}

		// ---- Déroulé ----

		private readonly Stopwatch _h = new();
		private readonly Func<bool> _pret;
		private readonly bool _son;
		private float _t, _o = -1, _pr, _sortie = -1;
		private bool _finie, _pause;
		public event Action Finie;

		// pret : le launcher a fini de charger. La barre attend ce moment avant de se remplir jusqu'au bout.
		public Intro(Func<bool> pret, bool son) { _pret = pret; _son = son; Focusable = true; }

		protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
		{
			base.OnAttachedToVisualTree(e);
			if (_son) Son.Jouer();
			_h.Restart();
			TopLevel.GetTopLevel(this)?.RequestAnimationFrame(Tour);
		}

		private void Tour(TimeSpan _)
		{
			if (_finie) return;
			float t = (float)_h.Elapsed.TotalSeconds;
			// Au plus tard 5 s d'attente : on n'enferme personne derrière une connexion lente.
			bool pret = _pret() || t > Sortie + 5;
			if (_sortie < 0)
			{
				if (t > 5.2f && !pret && !_pause) { _pause = true; if (_son) Son.Pause(); }
				if (t >= Sortie && pret && (!_pause || _pr >= 1)) { _sortie = t; if (_pause && _son) Son.Reprendre(); }
			}
			float but = pret ? Auto(t) : Math.Min(Auto(t), .64f);
			_pr = Math.Max(_pr, _pause ? Math.Min(but, _pr + .03f) : but);
			Placer(t, _pr, _sortie < 0 ? -1 : t - _sortie);
			if (_o > 1.2f) { Fermer(false); return; }
			TopLevel.GetTopLevel(this)?.RequestAnimationFrame(Tour);
		}

		public void Fermer(bool couper)
		{
			if (_finie) return;
			_finie = true;
			if (couper && _son) Son.Couper();
			Finie?.Invoke();
		}

		public void Placer(float t, float pr, float o) { (_t, _pr, _o) = (t, pr, o); InvalidateVisual(); }

		public static float Auto(float t)
		{
			(float t, float p)[] P = { (3.95f, 0), (4.25f, .24f), (4.4f, .27f), (4.72f, .6f), (4.86f, .64f), (5.25f, 1) };
			for (int i = 1; i < P.Length; i++)
				if (t < P[i].t) return t < P[0].t ? 0 : Mix(P[i - 1].p, P[i].p, Io(Seg(t, P[i - 1].t, P[i].t)));
			return 1;
		}

		public override void Render(DrawingContext c) => c.Custom(new Op(new Rect(Bounds.Size), k => Dessiner(k, (float)Bounds.Width, (float)Bounds.Height, _t, _pr, _o)));

		public class Op : ICustomDrawOperation
		{
			private readonly Action<SKCanvas> _d;
			public Op(Rect r, Action<SKCanvas> d) { Bounds = r; _d = d; }
			public Rect Bounds { get; }
			public bool HitTest(Point p) => Bounds.Contains(p);
			public bool Equals(ICustomDrawOperation o) => false;
			public void Dispose() { }
			public void Render(ImmediateDrawingContext c)
			{
				if (c.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } f) return;
				using var l = f.Lease();
				l.SkCanvas.Save();
				_d(l.SkCanvas);
				l.SkCanvas.Restore();
			}
		}

		// ---- Dessin ----

		private static void Fond(SKCanvas c, SKPath p, SKColor k, float a = 1, SKBlendMode m = SKBlendMode.SrcOver) { using var q = new SKPaint { Color = k.WithAlpha((byte)(Cl(a) * 255)), IsAntialias = true, BlendMode = m }; c.DrawPath(p, q); }
		private static void Rect(SKCanvas c, float x, float y, float w, float h, SKColor k, float a) { using var q = new SKPaint { Color = k.WithAlpha((byte)(Cl(a) * 255)), IsAntialias = true }; c.DrawRect(x, y, w, h, q); }
		private static void Tourner(SKCanvas c, float r) => c.RotateRadians(r);
		private static void Carre(SKCanvas c, float x, float y, float s, float rot, SKColor k, float a = 1)
		{
			if (s <= 0) return;
			c.Save(); c.Translate(x, y); Tourner(c, rot); Rect(c, -s / 2, -s / 2, s, s, k, a); c.Restore();
		}
		private static SKPath Forme(params float[] p) { var s = new SKPath(); s.MoveTo(p[0], p[1]); for (int i = 2; i < p.Length; i += 2) s.LineTo(p[i], p[i + 1]); s.Close(); return s; }
		public static void Logo(SKCanvas c) { Fond(c, Chapeau, Nuit); Fond(c, Cyan, CY); Fond(c, Rose, PK); }

		// t : temps ; pr : progression ; o : temps depuis le début de la sortie (-1 = pas encore)
		public static void Dessiner(SKCanvas c, float vw, float vh, float t, float pr, float o)
		{
			if (vw < 1 || vh < 1) return;
			var plein = new SKRect(0, 0, vw, vh);
			c.ClipRect(plein);
			c.SaveLayer(plein, null);
			Rect(c, 0, 0, vw, vh, Nuit, 1);
			float k = Math.Min(vw / W, vh / H), noir = Seg(t, 0, .35f);
			c.Save();
			c.Translate((vw - W * k) / 2, (vh - H * k) / 2);
			c.Scale(k);
			float land = t - 2.95f, shake = land > 0 && land < .35f ? Sin(land * 70) * 7 * MathF.Pow(1 - land / .35f, 2) : 0;
			c.Translate(0, shake);
			// 1. le petit bloc
			if (t < 1.18f && t > .12f)
			{
				float y, sx = 1, sy = 1, rot = 0; const float z = 54, top = SOL;
				float[] B = { .50f, .88f, 1.16f };
				if (t < B[0]) { float q = (t - .12f) / (B[0] - .12f); y = Mix(-80, top, q * q); }
				else if (t < B[1]) { float q = (t - B[0]) / (B[1] - B[0]); y = top - 230 * 4 * q * (1 - q); rot = Io(q) * PI / 2; }
				else { float q = (t - B[1]) / (B[2] - B[1]); y = top - 105 * 4 * q * (1 - q); rot = Io(Cl(q)) * PI / 2; }
				foreach (float b in B) { float e = t - b; if (e >= 0 && e < .12f) { float s = Sin(e / .12f * PI); sy = 1 - .38f * s; sx = 1 + .3f * s; } }
				if (t < B[0]) { sy = 1 + .35f * Seg(t, .2f, .5f); sx = 1 / sy; }
				float h = Cl(1 - (top - y) / 300);
				Rect(c, HX - z * (.5f + .5f * h), top + 8, z * (1 + h), 5, CY, .16f * h);
				c.Save(); c.Translate(HX, y); c.Scale(sx, sy); c.Translate(0, -z / 2); Tourner(c, rot); Rect(c, -z / 2, -z / 2, z, z, CY, 1); c.Restore();
				foreach (float b in B.Take(2))
				{
					float e = t - b;
					if (e > 0 && e < .4f)
						for (int i = 0; i < 6; i++)
						{
							float d = (i < 3 ? -1 : 1) * (30 + i % 3 * 26) * Out(e / .4f) * 1.6f;
							Carre(c, HX + d, top - Sin(e / .4f * PI) * (14 + 18 * (i % 3)), 9 * (1 - e / .4f) + 2, e * 8, i % 2 == 1 ? PK : CY, 1 - e / .4f);
						}
				}
			}
			// 2. explosion puis assemblage en chapeau
			float wipe = Seg(t, 2.12f, 2.5f), ligne = Mix(-60, 330, Io(wipe)), hop = Seg(t, 2.55f, 2.95f), hy = SOL, hsx = 1, hsy = 1, hrot = 0;
			if (t > 2.42f && t < 2.55f) { float s = Sin(Seg(t, 2.42f, 2.55f) * PI / 2); hsy = 1 - .12f * s; hsx = 1 + .07f * s; }
			if (hop > 0 && hop < 1) { hy = SOL - 115 * 4 * hop * (1 - hop); hrot = Sin(hop * PI) * -.13f; hsy = 1 + .07f * Sin(hop * PI); hsx = 1 / hsy; }
			if (land >= 0) { float s = MathF.Exp(-land * 7) * MathF.Cos(land * 19); hsy = 1 - .17f * s; hsx = 1 + .10f * s; }
			if (o < 0 && t > 4) hy += Sin((t - 4) * 2.4f) * -3 * Seg(t, 4, 4.6f);
			if (o >= 0) { float a = Seg(o, 0, .16f), b = Seg(o, .16f, .42f); hrot = -.16f * (Out(a) - Io(b)); hy -= 34 * Sin(Seg(o, 0, .42f) * PI); }
			// 3. lettres, derrière le chapeau
			float reste = 1 - (o >= 0 ? Seg(o, .38f, .6f) : 0);
			if (land > 0)
				for (int i = 0; i < Lettres.Length; i++)
				{
					Lettre g = Lettres[i];
					float q = Seg(t, 2.97f + i * .055f, 3.47f + i * .055f);
					if (q <= 0) continue;
					float tx = WX + (g.X + g.W / 2) * FS, e = Out(q), x = Mix(HX, tx, e), y = Mix(SOL - 40, WY, Back(q)), r = (1 - e) * (i - 3.5f) * .35f, s = FS / 1000 * Mix(.3f, 1, e);
					c.Save(); c.Translate(x, y); Tourner(c, r);
					c.Save(); c.Scale(s, -s); c.Translate(-g.W * 500, 0); Fond(c, g.P, i < 4 ? WH : CY, reste); c.Restore();
					if (g.Point is { } d)
					{
						int n = i == 1 ? 0 : 1;
						float dq = Seg(t, 3.46f + n * .14f, 3.68f + n * .14f), de = t - (3.68f + n * .14f);
						if (dq > 0)
						{
							float yy = -(d.Top + d.Bottom) / 2 * FS - (1 - dq * dq) * 420 - (de > 0 && de < .2f ? Sin(de / .2f * PI) * 20 : 0);
							Carre(c, ((d.Left + d.Right) / 2 - g.W / 2) * FS, yy, (d.Right - d.Left) * FS * 1.12f, (1 - dq) * 3, PK, reste * Cl(dq * 4));
						}
					}
					c.Restore();
				}
			// onde de blocs à l'atterrissage
			if (land > 0 && land < .75f)
			{
				float q = land / .75f;
				for (int i = 0; i < 34; i++)
				{
					int sd = i % 2 == 1 ? 1 : -1;
					Carre(c, HX + sd * (190 + (420 + 500 * Rnd(i + 3)) * Out(q)), SOL - Sin(Math.Min(1, q * 1.25f) * PI) * (30 + 150 * Rnd(i + 40)), (8 + 14 * Rnd(i + 9)) * (1 - q * .6f), q * 7 * sd, i % 3 != 0 ? CY : PK, 1 - q);
				}
			}
			if (t >= 1.16f && reste > 0)
			{
				c.Save(); c.Translate(HX, hy); Tourner(c, hrot); c.Scale(S * hsx, S * hsy); c.Translate(-CX, -205);
				// lisse à gauche de la ligne, blocs à droite
				if (wipe > 0)
				{
					c.Save();
					if (wipe < 1) { using var p = Forme(-400, -200, ligne + 40, -200, ligne - 60, 500, -400, 500); c.ClipPath(p, antialias: true); }
					Logo(c);
					if (o < 0 && t > 4)
					{
						float p = (t - 4) % 2.6f / 1.1f;
						if (p < 1) { c.ClipPath(Cyan, antialias: true); float X = Mix(-60, 330, p); using var f = Forme(X + 30, 0, X + 62, 0, X + 2, 260, X - 30, 260); Fond(c, f, SKColors.White, .55f); }
					}
					c.Restore();
				}
				if (wipe < 1)
				{
					c.Save();
					if (wipe > 0) { using var p = Forme(900, -600, ligne + 97, -600, ligne - 60, 500, 900, 500); c.ClipPath(p, antialias: true); }
					foreach (Bloc q in Blocs)
					{
						float e = t - 1.16f, b = Out(Cl(e / .42f)), g = Io(Seg(e, .26f + q.d, .62f + q.d));
						float bx = CX + (q.bx - HX) / S, by = 205 + (q.by - SOL) / S;
						float x = Mix(Mix(CX, bx, b), q.x, g), y = Mix(Mix(200, by, b), q.y, g) - Sin(g * PI) * 10;
						float pop = Seg(e, .62f + q.d, .76f + q.d), z = Mix(3.2f + 2.6f * Rnd(q.x * q.y), Q * .86f, g) * (1 + .45f * Sin(pop * PI));
						SKColor col = q.rose ? PK : CY;
						Carre(c, x, y, z, q.r * (1 - g) * (.4f + b), pop > 0 && pop < 1 ? Entre(SKColors.White, col, pop) : col);
					}
					c.Restore();
					if (wipe > 0)
					{
						c.Save(); c.ClipRect(new SKRect(-10, 30, 270, 230));
						using var tr = new SKPaint { Color = SKColors.White.WithAlpha((byte)(Cl(Sin(wipe * PI)) * 255)), StrokeWidth = 2.4f, Style = SKPaintStyle.Stroke, IsAntialias = true };
						c.DrawLine(ligne + 7, 30, ligne - 21, 230, tr); c.Restore();
					}
				}
				c.Restore();
			}
			// 4. barre de mini blocs
			float ba = Seg(t, 3.55f, 3.95f);
			if (ba > 0)
				for (int i = 0; i < NB; i++)
				{
					float a = Seg(ba, i / (float)NB * .6f, i / (float)NB * .6f + .4f);
					if (a <= 0) continue;
					float f = Cl(pr * NB - i), y = BY - (o >= 0 ? Sin(Seg(o, i * .008f, i * .008f + .22f) * PI) * 20 : 0), x = 960 - BW / 2 + i * (BS + BG) + BS / 2;
					Carre(c, x, y, BS * Back(a), 0, Vide, reste);
					if (f > 0) Carre(c, x, y, BS * f, 0, Entre(CY, PK, i / (NB - 1f)), reste);
				}
			// 5. l'écran s'ouvre en forme de chapeau sur le launcher
			if (o > .42f)
			{
				float q = Seg(o, .42f, 1.15f), cover = Math.Max(vw / k, vh / k) / 230;
				void Couche(float d, SKColor? col)
				{
					float qq = Cl((q - d) / (1 - d));
					if (qq <= 0) return;
					float z = cover * 5 * qq * qq * qq + S * Back(Math.Min(1, qq * 5));
					c.Save(); c.Translate(HX, Mix(SOL - (205 - CY0) * S, 540, q)); c.Scale(z); c.Translate(Mix(-CX, -120, q), Mix(-CY0, -128, q));
					Fond(c, Chapeau, col ?? SKColors.Black, 1, col == null ? SKBlendMode.DstOut : SKBlendMode.SrcOver); c.Restore();
				}
				Couche(0, CY); Couche(.14f, PK); Couche(.28f, null);
				if (q >= 1) c.Clear(SKColors.Transparent);
			}
			c.Restore();
			if (noir < 1) Rect(c, 0, 0, vw, vh, SKColors.Black, 1 - noir);
			c.Restore();
		}
	}

	// Le chapeau, en petit.
	public class LogoMini : Control
	{
		public override void Render(DrawingContext c) => c.Custom(new Intro.Op(new Rect(Bounds.Size), k => { k.Scale((float)Bounds.Width / 240); k.Translate(-10, -50); Intro.Logo(k); }));
	}

	// La même barre de mini blocs que dans l'intro : une vague qui passe tant que ça travaille.
	public class BarreBlocs : Control
	{
		private readonly Stopwatch _h = Stopwatch.StartNew();
		private bool _la;
		private readonly double _k;
		public float? Part;
		public BarreBlocs(double k = 1) { _k = k; Height = 14 * k; Width = (Intro.NB * 15 - 5) * k; }
		protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); _la = true; Tour(default); }
		protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); _la = false; }
		private void Tour(TimeSpan _) { if (!_la) return; InvalidateVisual(); TopLevel.GetTopLevel(this)?.RequestAnimationFrame(Tour); }
		public override void Render(DrawingContext c)
		{
			double t = _h.Elapsed.TotalSeconds * 1.1 % 1.4 - .2;
			for (int i = 0; i < Intro.NB; i++)
			{
				float p = i / (Intro.NB - 1f), f = Part is { } v ? Math.Clamp(v * Intro.NB - i, 0, 1) : (float)Math.Max(0, 1 - Math.Abs(p - t) * 4), g = Part == null ? f : 0;
				SKColor k = Intro.Entre(Intro.Vide, Intro.Entre(Intro.CY, Intro.PK, p), f);
				c.FillRectangle(new SolidColorBrush(Color.FromRgb(k.Red, k.Green, k.Blue)), new Rect(i * 15 * _k, (2 - 2 * g) * _k, 10 * _k, 10 * _k));
			}
		}
	}

	// Le son part directement à la carte son (48 kHz, stéréo, 16 bits) : ni décodeur ni bibliothèque en plus.
	internal static class Son
	{
		[StructLayout(LayoutKind.Sequential, Pack = 1)] private struct Format { public ushort Genre, Voies; public uint Freq, Debit; public ushort Bloc, Bits, Extra; }
		[StructLayout(LayoutKind.Sequential)] private struct Tete { public IntPtr Donnees; public uint Taille, Lus; public IntPtr Libre; public uint Drapeaux, Boucles; public IntPtr Suite, Reserve; }
		[StructLayout(LayoutKind.Sequential)] private struct Temps { public uint Genre, V1, V2; }
		[DllImport("winmm.dll")] private static extern int waveOutOpen(out IntPtr h, IntPtr sortie, ref Format f, IntPtr rappel, IntPtr instance, uint mode);
		[DllImport("winmm.dll")] private static extern int waveOutPrepareHeader(IntPtr h, IntPtr t, int taille);
		[DllImport("winmm.dll")] private static extern int waveOutWrite(IntPtr h, IntPtr t, int taille);
		[DllImport("winmm.dll")] private static extern int waveOutPause(IntPtr h);
		[DllImport("winmm.dll")] private static extern int waveOutRestart(IntPtr h);
		[DllImport("winmm.dll")] private static extern int waveOutReset(IntPtr h);
		[DllImport("winmm.dll")] private static extern int waveOutClose(IntPtr h);
		[DllImport("winmm.dll")] private static extern int waveOutGetPosition(IntPtr h, ref Temps t, int taille);

		private static IntPtr _h, _donnees, _tete;

		public static void Jouer()
		{
			if (!OperatingSystem.IsWindows()) return;
			try
			{
				Couper();
				var f = new Format { Genre = 1, Voies = 2, Freq = 48000, Debit = 192000, Bloc = 4, Bits = 16 };
				int r = waveOutOpen(out _h, new IntPtr(-1), ref f, IntPtr.Zero, IntPtr.Zero, 0);
				if (r != 0) { _h = IntPtr.Zero; Noyau.Noter("son : sortie audio refusée, code " + r); return; }
				byte[] d = Noyau.Ressource("intro.pcm");
				int n = Marshal.SizeOf<Tete>();
				if (_donnees == IntPtr.Zero)
				{
					_donnees = Marshal.AllocHGlobal(d.Length);
					Marshal.Copy(d, 0, _donnees, d.Length);
					_tete = Marshal.AllocHGlobal(n);
				}
				Marshal.StructureToPtr(new Tete { Donnees = _donnees, Taille = (uint)d.Length }, _tete, false);
				int a = waveOutPrepareHeader(_h, _tete, n), b = waveOutWrite(_h, _tete, n);
				Noyau.Noter($"son : ouvert, préparé {a}, envoyé {b}");
				DispatcherTimer.RunOnce(() =>
				{
					if (_h == IntPtr.Zero) return;
					var t = new Temps { Genre = 4 };
					waveOutGetPosition(_h, ref t, Marshal.SizeOf<Temps>());
					Noyau.Noter($"son : {t.V1 / (t.Genre == 4 ? 192000.0 : 48000.0):0.00} s jouées au bout de 2 s");
				}, TimeSpan.FromSeconds(2));
			}
			catch (Exception e) { Noyau.Noter("son : " + e.Message); }
		}

		public static void Pause() { if (_h != IntPtr.Zero) waveOutPause(_h); }
		public static void Reprendre() { if (_h != IntPtr.Zero) waveOutRestart(_h); }
		public static void Couper()
		{
			if (_h == IntPtr.Zero) return;
			waveOutReset(_h);
			waveOutClose(_h);
			_h = IntPtr.Zero;
		}
	}
}
