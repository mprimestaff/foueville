using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ModLoader;
using ReLogic.Graphics;

namespace Foueville
{
	// Les mauvais coups du Grand Patron contre l'écran : il le casse, l'écrase, l'éteint, le retourne, le fait buguer, ou le tamponne.
	// Presque tous partent d'une photo de l'image en cours : le jeu continue dessous, et aucun ne cache l'écran plus de deux secondes et demie.
	public class PatronFarces : ModSystem
	{
		public enum Sorte { Rien, Casse, Ecrase, Tele, Retourne, Bug, Tampon, Panne }

		private struct Eclat { public Vector2 A, B, C, Centre, Vitesse; public float Delai, Tour; }
		private static Sorte _sorte, _veut;
		private static float _t;
		private static Texture2D _photo;
		private static Color[] _pixels;
		private static readonly List<Eclat> _eclats = new();
		private static BasicEffect _effet;
		private static VertexPositionColorTexture[] _sommets;
		private static int _photos;

		public static void Lancer(Sorte s) { if (!Main.dedServ) _veut = s; }

		// À chaque boss sa farce.
		public static Sorte Pour(int boss) => boss switch { 50 or 668 or 134 or 398 or 113 => Sorte.Casse, 4 or 657 => Sorte.Bug, 13 or 266 or 370 => Sorte.Tampon, 35 or 125 => Sorte.Panne, 127 or 439 or 222 => Sorte.Tele, 262 or 245 => Sorte.Retourne, _ => Sorte.Ecrase };

		public override void Load() { if (!Main.dedServ) Main.OnPostDraw += Dessiner; }
		public override void Unload()
		{
			Main.OnPostDraw -= Dessiner;
			_pixels = null; _sommets = null;
			Texture2D p = _photo; BasicEffect e = _effet;
			(_photo, _effet) = (null, null);
			if (!Main.dedServ) Main.QueueMainThreadAction(() => { p?.Dispose(); e?.Dispose(); });
		}
		public override void OnWorldUnload() => (_sorte, _veut) = (Sorte.Rien, Sorte.Rien);

		private static float Doux(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0f, 1f); return x * x * (3f - 2f * x); }
		private static void Son(string n, float ton = 0f) => SoundEngine.PlaySound(new SoundStyle("Foueville/Sons/" + n) { Volume = 1f, Pitch = ton });

		private static bool Photographier(GraphicsDevice g)
		{
			try
			{
				int l = g.PresentationParameters.BackBufferWidth, h = g.PresentationParameters.BackBufferHeight;
				if (_pixels == null || _pixels.Length != l * h) _pixels = new Color[l * h];
				if (_photo == null || _photo.IsDisposed || _photo.Width != l || _photo.Height != h) { _photo?.Dispose(); _photo = new Texture2D(g, l, h); }
				g.GetBackBufferData(_pixels);
				for (int i = 0; i < _pixels.Length; i++) _pixels[i].A = 255;
				_photo.SetData(_pixels);
				return true;
			}
			catch (Exception e) { Foueville.Moi.Logger.Warn("Photo de l'écran : " + e.Message); return false; }
		}

		// Des éclats de verre autour du point d'impact : des anneaux irréguliers, de plus en plus grands.
		private static void Briser(int l, int h, Vector2 ou)
		{
			_eclats.Clear();
			const int parts = 15;
			float max = MathF.Sqrt(l * l + h * h);
			float[] r = { 0f, 0.035f, 0.09f, 0.18f, 0.32f, 0.55f, 1.05f };
			var p = new Vector2[r.Length, parts];
			for (int i = 0; i < r.Length; i++)
				for (int k = 0; k < parts; k++)
				{
					float a = (k + (i % 2) * 0.5f + Main.rand.NextFloat(-0.28f, 0.28f)) * MathF.Tau / parts, d = r[i] * max * (i == 0 ? 0f : Main.rand.NextFloat(0.8f, 1.2f));
					p[i, k] = ou + new Vector2(MathF.Cos(a), MathF.Sin(a)) * d;
				}
			void E(Vector2 a, Vector2 b, Vector2 c)
			{
				Vector2 m = (a + b + c) / 3f, v = m - ou;
				float d = v.Length();
				if (d > 1f) v /= d;
				_eclats.Add(new Eclat { A = a, B = b, C = c, Centre = m, Vitesse = v * Main.rand.NextFloat(40f, 260f) + new Vector2(0f, -Main.rand.NextFloat(0f, 160f)), Delai = d / max * 0.5f + Main.rand.NextFloat(0.22f), Tour = Main.rand.NextFloat(-4f, 4f) });
			}
			for (int i = 0; i + 1 < r.Length; i++)
				for (int k = 0; k < parts; k++)
				{
					int q = (k + 1) % parts;
					if (i > 0) E(p[i, k], p[i, q], p[i + 1, k]);
					E(p[i, q], p[i + 1, q], p[i + 1, k]);
				}
		}

		private static void Dessiner(GameTime temps)
		{
			if (Main.dedServ || Main.gameMenu) { _sorte = _veut = Sorte.Rien; return; }
			GraphicsDevice g = Main.instance.GraphicsDevice;
			if (_veut != Sorte.Rien)
			{
				(_sorte, _veut, _t, _photos) = (_veut, Sorte.Rien, 0f, 0);
				if (_sorte is not (Sorte.Tampon or Sorte.Panne) && !Photographier(g)) { _sorte = Sorte.Rien; return; }
				switch (_sorte)
				{
					case Sorte.Casse: Briser(_photo.Width, _photo.Height, new Vector2(_photo.Width * Main.rand.NextFloat(0.38f, 0.62f), _photo.Height * Main.rand.NextFloat(0.34f, 0.56f))); Son("Verre"); Son("Boum", 0.3f); PatronScene.Secouer(1f); break;
					case Sorte.Ecrase: Son("Monte", 0.5f); break;
					case Sorte.Tele: Son("Laser", -0.5f); break;
					case Sorte.Retourne: Son("Monte"); break;
					case Sorte.Bug: Son("Alerte", -0.4f); break;
					case Sorte.Tampon: break;
					case Sorte.Panne: Son("Alerte"); break;
				}
			}
			if (_sorte == Sorte.Rien) return;
			float avant = _t;
			_t += Math.Clamp((float)temps.ElapsedGameTime.TotalSeconds, 0f, 0.05f);
			int l = g.PresentationParameters.BackBufferWidth, h = g.PresentationParameters.BackBufferHeight;
			SpriteBatch sb = Main.spriteBatch;
			if (_sorte == Sorte.Casse) { Verre(g, l, h); return; }
			if (_sorte == Sorte.Bug && (int)(_t / 0.4f) > _photos && _t < 1.5f) { _photos++; Photographier(g); }
			sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
			try
			{
				void Noir(Rectangle r, float a = 1f) => Dessin.Plein(sb, r, Color.Black * a);
				switch (_sorte)
				{
					case Sorte.Ecrase: // une presse descend et aplatit l'image
					{
						float u = MathF.Min(1f, _t / 0.55f), haut = h * u * u;
						if (avant < 0.55f && _t >= 0.55f) { Son("Boum"); PatronScene.Secouer(1f); }
						if (_t < 0.55f) { sb.Draw(_photo, new Rectangle(0, (int)haut, l, (int)(h - haut) + 1), Color.White); Dessin.Plein(sb, new Rectangle(0, 0, l, (int)haut), new Color(10, 10, 26)); Dessin.Plein(sb, new Rectangle(0, (int)haut - 14, l, 14), new Color(236, 68, 255)); Dessin.Plein(sb, new Rectangle(0, (int)haut - 20, l, 5), new Color(40, 204, 255)); }
						else if (_t < 0.95f) { float v = Doux(0.55f, 0.95f, _t); Dessin.Plein(sb, new Rectangle(0, 0, l, (int)(h * (1f - v))), new Color(10, 10, 26)); Dessin.Plein(sb, new Rectangle(0, (int)(h * (1f - v)) - 14, l, 14), new Color(236, 68, 255)); }
						else _sorte = Sorte.Rien;
						break;
					}
					case Sorte.Tele: // une vieille télé qu'on éteint, puis qu'on rallume
						if (_t < 1.25f)
						{
							Noir(new Rectangle(0, 0, l, h));
							float u = Doux(0f, 0.28f, _t), v = Doux(0.28f, 0.5f, _t);
							int hh = Math.Max(3, (int)(h * (1f - u))), ll = Math.Max(2, (int)(l * (1f - v)));
							if (_t < 0.55f) { var r = new Rectangle((l - ll) / 2, (h - hh) / 2, ll, hh); sb.Draw(_photo, r, Color.White); Dessin.Plein(sb, r, Color.White * (0.85f * u)); }
						}
						else if (_t < 1.6f) { float v = Doux(1.25f, 1.6f, _t); int hh = (int)(h * v / 2f); Noir(new Rectangle(0, 0, l, h / 2 - hh)); Noir(new Rectangle(0, h / 2 + hh, l, h / 2 - hh + 2)); Dessin.Plein(sb, new Rectangle(0, h / 2 - hh, l, hh * 2), Color.White * (0.6f * (1f - v))); }
						else _sorte = Sorte.Rien;
						break;
					case Sorte.Retourne: // la tête en bas
						if (_t < 2f)
						{
							Noir(new Rectangle(0, 0, l, h));
							float a = MathF.PI * (Doux(0f, 0.5f, _t) + Doux(1.45f, 1.95f, _t)), k = 1f - 0.42f * MathF.Abs(MathF.Sin(a));
							sb.Draw(_photo, new Vector2(l / 2f, h / 2f), null, Color.White, a, new Vector2(_photo.Width / 2f, _photo.Height / 2f), k, SpriteEffects.None, 0f);
						}
						else _sorte = Sorte.Rien;
						break;
					case Sorte.Bug: // l'image se décale par bandes
						if (_t < 1.7f)
						{
							var gr = new Random((int)(_t * 11f));
							for (int y = 0; y < h;)
							{
								int e = gr.Next(h / 60, h / 9), dx = gr.Next(3) == 0 ? gr.Next(-l / 7, l / 7) : gr.Next(-8, 8);
								var s = new Rectangle(0, y, l, Math.Min(e, h - y));
								sb.Draw(_photo, new Rectangle(dx, y, l, s.Height), s, Color.White);
								if (dx != 0) { var bord = new Rectangle(dx > 0 ? 0 : l + dx, y, Math.Abs(dx), s.Height); Dessin.Plein(sb, bord, gr.Next(2) == 0 ? new Color(40, 204, 255) : new Color(236, 68, 255)); }
								y += e;
							}
						}
						else _sorte = Sorte.Rien;
						break;
					case Sorte.Tampon: // « REFUSÉ », en travers de l'écran
					{
						if (avant < 0.28f && _t >= 0.28f) { Son("Tampon"); Son("Boum", 0.2f); PatronScene.Secouer(1f); }
						float u = Doux(0f, 0.28f, _t), a = _t < 0.28f ? u : 1f - Doux(4.2f, 5f, _t);
						DynamicSpriteFont f = FontAssets.DeathText.Value;
						const string m = "EN 3D ? REFUSÉ";
						Vector2 d = f.MeasureString(m);
						float k = l * 0.62f / d.X * (1f + 1.6f * (1f - u));
						Color c = new Color(226, 34, 60) * (0.86f * a);
						var o = new Vector2(l / 2f, h * 0.45f);
						sb.DrawString(f, m, o, c, -0.2f, d / 2f, k, SpriteEffects.None, 0f);
						Vector2 x = new(MathF.Cos(-0.2f), MathF.Sin(-0.2f)), y = new(-x.Y, x.X);
						foreach (int s in new[] { -1, 1 })
						{
							Trait(sb, o + y * s * d.Y * k * 0.56f, d.X * k * 1.1f, 9f * h / 900f, -0.2f, c);
							Trait(sb, o + x * s * d.X * k * 0.55f, d.Y * k * 1.12f, 9f * h / 900f, -0.2f + MathF.PI / 2f, c);
						}
						if (_t > 5f) _sorte = Sorte.Rien;
						break;
					}
					case Sorte.Panne: // le système de MiniCorp fait mine de planter
					{
						if (_t > 2.5f) { _sorte = Sorte.Rien; break; }
						Dessin.Plein(sb, new Rectangle(0, 0, l, h), new Color(20, 16, 92));
						float k = h / 900f, x = l * 0.14f, y = h * 0.20f;
						Dessin.Texte(sb, "MiniCorp OS", x, y, new Color(236, 68, 255), 2.6f * k);
						Dessin.Texte(sb, "Une erreur est survenue : la dimension Z n'est pas autorisée.", x, y + 120 * k, Color.White, 1.5f * k);
						int pc = (int)(Doux(0.3f, 1.8f, _t) * 99f);
						Dessin.Texte(sb, $"Suppression du relief en cours... {pc} %", x, y + 190 * k, Color.White, 1.5f * k);
						Dessin.Plein(sb, new Rectangle((int)x, (int)(y + 250 * k), (int)(l * 0.6f), (int)(20 * k)), new Color(44, 40, 140)); Dessin.Plein(sb, new Rectangle((int)x, (int)(y + 250 * k), (int)(l * 0.6f * pc / 99f), (int)(20 * k)), new Color(40, 204, 255));
						if (_t > 1.9f) Dessin.Texte(sb, "Échec. Y a encore du relief derrière vous.", x, y + 300 * k, new Color(255, 200, 90), 1.5f * k);
						break;
					}
				}
			}
			finally { sb.End(); }
		}

		private static void Trait(SpriteBatch sb, Vector2 o, float long_, float gros, float a, Color c) => sb.Draw(TextureAssets.MagicPixel.Value, o, new Rectangle(0, 0, 1, 1), c, a, new Vector2(0.5f, 0.5f), new Vector2(long_, gros), SpriteEffects.None, 0f);

		private static void Verre(GraphicsDevice g, int l, int h)
		{
			const float tient = 0.75f;
			if (_t > 2.6f) { _sorte = Sorte.Rien; return; }
			_effet ??= new BasicEffect(g) { TextureEnabled = true, VertexColorEnabled = true, LightingEnabled = false };
			(_effet.World, _effet.View, _effet.Projection, _effet.Texture) = (Matrix.Identity, Matrix.Identity, Matrix.CreateOrthographicOffCenter(0f, l, h, 0f, -1f, 1f), _photo);
			if (_sommets == null || _sommets.Length < _eclats.Count * 6) _sommets = new VertexPositionColorTexture[_eclats.Count * 6];
			int n = 0;
			for (int passe = 0; passe < 2; passe++) // d'abord la tranche claire du verre, puis l'image
				foreach (Eclat e in _eclats)
				{
					float u = Math.Max(0f, _t - tient - e.Delai), angle = e.Tour * u + 0.006f * e.Tour * Math.Min(1f, _t * 12f), vie = 1f - Doux(0.9f, 1.3f, u);
					if (vie <= 0f) continue;
					Vector2 d = e.Vitesse * u + new Vector2(0f, 1700f * u * u) * (h / 900f) + e.Vitesse * 0.012f;
					float s = (passe == 0 ? 1f : 0.985f) * (1f - 0.25f * Math.Min(1f, u)), c = MathF.Cos(angle), si = MathF.Sin(angle);
					float clair = 0.86f + 0.16f * MathF.Sin(e.Tour * 3f);
					Color teinte = passe == 0 ? new Color(190, 240, 255) * (0.75f * vie) : new Color(clair, clair, clair, 1f) * vie;
					foreach (Vector2 p in new[] { e.A, e.B, e.C })
					{
						Vector2 q = (p - e.Centre) * s;
						if (passe == 1 && q.LengthSquared() > 4f) q -= Vector2.Normalize(q) * 1.6f;
						_sommets[n++] = new VertexPositionColorTexture(new Vector3(e.Centre.X + d.X + q.X * c - q.Y * si, e.Centre.Y + d.Y + q.X * si + q.Y * c, 0f), teinte, passe == 0 ? new Vector2(-1f, -1f) : new Vector2(p.X / _photo.Width, p.Y / _photo.Height));
					}
				}
			if (n == 0) { _sorte = Sorte.Rien; return; }
			if (_t < tient + 0.02f) { SpriteBatch sb = Main.spriteBatch; sb.Begin(); Dessin.Plein(sb, new Rectangle(0, 0, l, h), Color.Black); sb.End(); }
			(g.BlendState, g.DepthStencilState, g.RasterizerState, g.SamplerStates[0]) = (BlendState.AlphaBlend, DepthStencilState.None, RasterizerState.CullNone, SamplerState.LinearClamp);
			int moitie = n / 2;
			Texture2D blanc = TextureAssets.MagicPixel.Value;
			for (int passe = 0; passe < 2; passe++)
			{
				_effet.Texture = passe == 0 ? blanc : _photo;
				foreach (EffectPass p in _effet.CurrentTechnique.Passes) { p.Apply(); g.DrawUserPrimitives(PrimitiveType.TriangleList, _sommets, passe * moitie, moitie / 3); }
			}
		}
	}
}
