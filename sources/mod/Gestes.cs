using System;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using TerraVoxel.Rendering;

namespace Foueville
{
	// Animations de l'objet tenu en vue normale. Le jeu fait déjà le coup, la marche et la boisson ; on ajoute le reste.
	public static class Gestes
	{
		private delegate Matrix OrigPose(int objet, HeldHold tenue, in HeldMotion geste);
		private delegate void OrigDessin(HeldItemRenderer soi, BasicEffect effet, int objet, float aspect, in HeldMotion geste, HeldHold tenue);

		private enum Genre { Rien, Arc, Tir, Baton, Livre }

		private static MethodInfo _modele;
		private static FieldInfo _ecran;
		public static float Force = -1f; // le banc fige un geste pour le photographier

		public static void Brancher()
		{
			Protection.Brancher(typeof(HeldItemPose), "ForItem", Pose, typeof(int), typeof(HeldHold), typeof(HeldMotion).MakeByRefType());
			Protection.Brancher(typeof(HeldItemRenderer), "Draw", Dessin, typeof(BasicEffect), typeof(int), typeof(float), typeof(HeldMotion).MakeByRefType(), typeof(HeldHold));
			Protection.Brancher(typeof(HeldItemPose), "Projection", Projection, typeof(float));
			_modele = Jeu.Methode(typeof(HeldItemRenderer), "GetModel", typeof(int), typeof(bool), typeof(bool));
			_ecran = typeof(HeldItemRenderer).GetField("_device", Jeu.Tout);
		}

		// Pour la revue : ne garder que le coin de l'écran où se tient l'objet.
		public static bool Coin;
		public static string Nom(int objet, HeldHold tenue) => De(objet, tenue).ToString();
		public static string Forme(Item o)
		{
			Texture2D t = Terraria.GameContent.TextureAssets.Item[o.type].Value;
			Rectangle f = Main.itemAnimations[o.type]?.GetFrame(t) ?? t.Bounds;
			var p = new Color[f.Width * f.Height];
			t.GetData(0, f, p, 0, p.Length);
			return ItemKinds.ShapeOf(o, ItemSculpt.Diagonal(p, f.Width, f.Height), f.Width, f.Height).ToString();
		}

		private delegate Matrix OrigProjection(float aspect);
		private static Matrix Projection(OrigProjection orig, float aspect) => Coin ? orig(aspect) * Matrix.CreateScale(1.9f, 1.55f, 1f) * Matrix.CreateTranslation(-0.95f, 0.6f, 0f) : orig(aspect);

		private static float Doux(float a, float b, float x)
		{
			x = Math.Clamp((x - a) / (b - a), 0f, 1f);
			return x * x * (3f - 2f * x);
		}

		private static float Temps(in HeldMotion g) => Force >= 0f ? Force : g.Swing > 0f ? g.Swing : g.Stroke.Style != SwingStyle.None && !g.Stroke.Into ? g.Stroke.Phase : 0f; // pour une arme, le jeu vide Swing et compte dans Stroke

		private static Genre De(int objet, HeldHold tenue)
		{
			if (!ContentSamples.ItemsByType.TryGetValue(objet, out Item o))
				return Genre.Rien;
			if (o.damage <= 0) // cristaux, miroirs, invocations : on les lève devant soi
				return o.useStyle == ItemUseStyleID.HoldUp && tenue != HeldHold.HeldUp ? Genre.Livre : Genre.Rien;
			if (tenue == HeldHold.Bow)
				return Genre.Arc;
			if (tenue == HeldHold.Aimed)
				return o.pick > 0 || o.axe > 0 || o.hammer > 0 ? Genre.Rien : Genre.Tir;
			if (!o.CountsAsClass(DamageClass.Magic) && !o.CountsAsClass(DamageClass.Summon))
				return Genre.Rien;
			return tenue == HeldHold.Swung ? Genre.Baton : Genre.Livre;
		}

		// 0 : corde au repos, 1 : tendue. La flèche part au début du geste, puis on en remet une et on retend.
		private static float Tension(float t)
		{
			if (t <= 0f || t >= 1f)
				return 0f;
			bool continue_ = Force >= 0f || Main.mouseLeft;
			return Doux(0.3f, 0.85f, t) * (continue_ ? 1f : 1f - Doux(0.86f, 1f, t));
		}

		private static Matrix Autour(Vector3 p, Matrix m) => Matrix.CreateTranslation(-p) * m * Matrix.CreateTranslation(p);

		private static Matrix Pose(OrigPose orig, int objet, HeldHold tenue, in HeldMotion geste)
		{
			HeldMotion g = geste;
			if (Reglages.Moi.Animations) HeldItemPose.Animation = HandAnimation.Realistic; // élan, frappe, retour : le mod 3D les avait, mais éteints
			float t = Temps(in geste);
			Genre genre = De(objet, tenue);
			// Le coup d'épée du jeu sort le bâton et le livre de l'écran : eux ont leur propre geste.
			g.Swing = Reglages.Moi.Animations && genre is (Genre.Baton or Genre.Livre) ? 0f : Force >= 0f ? t : geste.Swing;
			if (Reglages.Moi.Animations && !_gauche)
			{
				if (genre is Genre.Baton or Genre.Livre) g.Stroke = default;
				else if (tenue == HeldHold.Swung && genre == Genre.Rien) Enchainer(objet, t);
				if (_rang >= 0 && t > 0f && g.Stroke.Style == SwingStyle.Cut)
				{
					g.Stroke.Flat = _rang == 1;
					if (_rang == 2) g.Stroke.Heavy = 1f;
				}
			}
			Matrix w = orig(objet, tenue, in g);
			Vector3 main = Vector3.Transform(tenue == HeldHold.Swung ? new Vector3(-0.42f, -0.42f, 0f) : new Vector3(0f, -0.2f, 0f), w);
			float cote = main.X < 0f ? -1f : 1f;
			if (Modeles.EstPlat(objet))
				// Un objet fin se voit mal par la tranche : on le tourne un peu pour montrer l'image.
				w *= Autour(main, Matrix.CreateScale(0.78f) * Matrix.CreateRotationY(MathHelper.ToRadians(24f) * cote));
			if (!Reglages.Moi.Animations)
				return w;

			float s = Main.GlobalTimeWrappedHourly;
			Matrix m = Matrix.Identity;
			Vector3 va = Vector3.Zero;
			float bas = Math.Clamp(geste.Lowered, 0f, 1f);
			if (bas > 0f) // on sort l'objet : il arrive en tournant
				m *= Matrix.CreateRotationX(MathHelper.ToRadians(-38f) * bas) * Matrix.CreateRotationZ(MathHelper.ToRadians(22f) * bas * cote);
			if (t <= 0f && geste.Eat <= 0f && Force < 0f) // respiration
			{
				va.Y += 0.0065f * MathF.Sin(s * 1.7f);
				m *= Matrix.CreateRotationZ(MathHelper.ToRadians(0.7f) * MathF.Sin(s * 1.1f));
			}
			float pousse = !_gauche && t > 0f && t < 1f ? MathF.Sin(MathF.Sqrt(t) * MathF.PI) : 0f;
			if (!_gauche && _rang == 2 && t > 0f && t < 1f && g.Stroke.Style == SwingStyle.Cut) // le troisième coup : plus d'élan, et tout le poids vers l'avant
			{
				float arme = Doux(0f, 0.14f, t) * (1f - Doux(0.14f, 0.3f, t)), frappe = Doux(0.14f, 0.38f, t) * (1f - Doux(0.5f, 0.95f, t));
				m *= Matrix.CreateRotationX(MathHelper.ToRadians(13f) * arme - MathHelper.ToRadians(9f) * frappe);
				va += new Vector3(-0.04f * frappe * cote, 0.05f * arme + 0.03f * frappe, 0.03f * arme - 0.14f * frappe);
			}
			if (_bond != 0f) // l'arme pèse : elle traîne quand on saute et s'enfonce quand on retombe
			{
				va.Y -= 0.05f * _bond;
				m *= Matrix.CreateRotationX(MathHelper.ToRadians(7f) * _bond);
			}
			switch (genre)
			{
				case Genre.Arc:
				{
					float p = Tension(t), secousse = t > 0f && t < 0.25f ? MathF.Sin(t * 110f) * (1f - t / 0.25f) : 0f;
					// La corde s'écarte des branches quand on tire.
					w = Matrix.CreateScale(1f + 0.28f * p, 1f - 0.06f * p, 1f) * w;
					va += new Vector3(-0.05f * p * cote + 0.008f * secousse, 0.03f * p, 0.07f * p);
					m *= Matrix.CreateRotationZ(MathHelper.ToRadians(9f) * p * cote + 0.02f * secousse);
					break;
				}
				case Genre.Tir:
				{
					float k = HeldItemPose.KickAmount(t);
					bool lourd = ContentSamples.ItemsByType[objet].useAnimation >= 28;
					va += new Vector3(0f, 0.025f * k, (lourd ? 0.13f : 0.07f) * k);
					m *= Matrix.CreateRotationX(MathHelper.ToRadians(lourd ? 13f : 7f) * k);
					if (lourd && t > 0.4f && t < 0.9f) // on recharge
					{
						float r = MathF.Sin((t - 0.4f) / 0.5f * MathF.PI);
						va += new Vector3(0f, -0.05f * r, 0.03f * r);
						m *= Matrix.CreateRotationZ(MathHelper.ToRadians(-14f) * r * cote);
					}
					break;
				}
				case Genre.Baton:
					va += new Vector3(-0.08f * cote, 0.08f, -0.14f) * pousse;
					m *= Matrix.CreateRotationX(MathHelper.ToRadians(-16f) * pousse);
					break;
				case Genre.Livre:
					va += new Vector3(-0.06f * cote * pousse, 0.02f + 0.012f * MathF.Sin(s * 2.3f) + 0.1f * pousse, -0.05f * pousse);
					m *= Matrix.CreateRotationY(MathHelper.ToRadians(26f) * pousse * cote) * Matrix.CreateRotationZ(MathHelper.ToRadians(5f) * MathF.Sin(t * 40f) * pousse);
					break;
			}
			return w * Autour(main, m) * Matrix.CreateTranslation(va);
		}

		private static float _avantT, _finCoup, _bond, _vBond;
		private static int _rang = -1;

		// Le poids de l'arme quand on saute et qu'on retombe, comme au bout d'un ressort.
		public static void Peser()
		{
			float but = Math.Clamp(Jeu.G.Player.Velocity.Y / 16f, -1f, 1f);
			_vBond += ((but - _bond) * 120f - _vBond * 13f) / 60f;
			_bond += _vBond / 60f;
			if (Math.Abs(_bond) < 0.002f && Math.Abs(_vBond) < 0.01f) (_bond, _vBond) = (0f, 0f);
		}

		// Trois coups qui s'enchaînent : taille, revers, puis un grand coup en avant. On repart du premier si on s'arrête.
		private static void Enchainer(int objet, float t)
		{
			Item o = ContentSamples.ItemsByType[objet];
			if (o.damage <= 0 || o.pick > 0 || o.axe > 0 || o.hammer > 0 || !o.CountsAsClass(DamageClass.Melee)) { _rang = -1; return; }
			float s = Main.GlobalTimeWrappedHourly;
			if (t > 0f && (_avantT <= 0f || t < _avantT - 0.25f)) _rang = Math.Abs(s - _finCoup) < 0.7f ? (_rang + 1) % 3 : 0;
			if (t > 0f) _finCoup = s;
			_avantT = t;
		}

		private static void Dessin(OrigDessin orig, HeldItemRenderer soi, BasicEffect effet, int objet, float aspect, in HeldMotion geste, HeldHold tenue)
		{
			Genre genre = Reglages.Moi.Animations ? De(objet, tenue) : Genre.Rien;
			float t = Temps(in geste);
			Vector3 couleur = effet.DiffuseColor;
			if (genre is (Genre.Baton or Genre.Livre) && t > 0f && t < 1f)
				effet.DiffuseColor = couleur * (1f + 0.9f * MathF.Sin(MathF.Sqrt(t) * MathF.PI));
			orig(soi, effet, objet, aspect, in geste, tenue);
			effet.DiffuseColor = couleur;
			if (genre == Genre.Arc)
				Fleche(soi, effet, objet, t);
			else if (genre == Genre.Tir && t > 0f && t < 0.16f)
				Flamme(soi, effet, objet, t);
			if (Coin || Force >= 0f || Torche.EnMain(in geste) is not { } autre) return;
			_gauche = true;
			try { orig(soi, effet, autre.Objet, aspect, in autre.Geste, autre.Tenue); }
			finally { _gauche = false; }
		}
		private static bool _gauche; // on dessine la torche de l'autre main

		private static void Fleche(HeldItemRenderer soi, BasicEffect effet, int objet, float t)
		{
			float p = Tension(t), entree = Doux(0.18f, 0.34f, t);
			if (t <= 0f || t >= 1f || entree <= 0f)
				return;
			int fleche = Main.LocalPlayer.ChooseAmmo(ContentSamples.ItemsByType[objet])?.type ?? ItemID.WoodenArrow;
			if (_modele.Invoke(soi, new object[] { fleche, true, false }) is not { } m || (int)Jeu.Lire(m, "TriangleCount") == 0)
				return;
			Matrix arc = effet.World;
			// L'image de la flèche est debout : on la couche dans l'axe de tir et on la recule avec la corde.
			effet.World = Matrix.CreateScale(0.62f) * Matrix.CreateRotationZ(MathHelper.PiOver2) * Matrix.CreateTranslation(0.16f - 0.2f * p - 0.25f * (1f - entree), 0f, 0f) * arc;
			Tracer(soi, effet, m);
			effet.World = arc;
		}

		private static void Tracer(HeldItemRenderer soi, BasicEffect effet, object m)
		{
			var g = (GraphicsDevice)_ecran.GetValue(soi);
			effet.CurrentTechnique.Passes[0].Apply();
			g.SetVertexBuffer((VertexBuffer)Jeu.Lire(m, "Vertices"));
			g.Indices = (IndexBuffer)Jeu.Lire(m, "Indices");
			g.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, (int)Jeu.Lire(m, "VertexCount"), 0, (int)Jeu.Lire(m, "TriangleCount"));
		}

		private static readonly VertexPositionColor[] Feu = new VertexPositionColor[36];

		// Flamme au bout du canon : trois croix de gros pixels, dans le style du jeu.
		private static void Flamme(HeldItemRenderer soi, BasicEffect effet, int objet, float t)
		{
			var g = (GraphicsDevice)_ecran.GetValue(soi);
			Item o = ContentSamples.ItemsByType[objet];
			Texture2D image = Terraria.GameContent.TextureAssets.Item[objet].Value;
			float cote = Math.Max(image.Width, image.Height), px = HeldItemPose.PixelSize((int)cote);
			float force = 1f - t / 0.16f, taille = px * (o.useAnimation >= 28 ? 13f : 9f) * (0.5f + 0.5f * force);
			var bout = new Vector3(image.Width * 0.5f * px + taille * 0.55f, image.Height * 0.2f * px, 0f);
			int n = 0;
			void Carre(float l, float h, float z, Color c)
			{
				Vector3 a = bout + new Vector3(-l, -h, z), b = bout + new Vector3(-l, h, z), d = bout + new Vector3(l, h, z), e = bout + new Vector3(l, -h, z);
				foreach (Vector3 v in new[] { a, b, d, a, d, e })
					Feu[n++] = new VertexPositionColor(v, c);
			}
			for (int k = 0; k < 2; k++)
			{
				float z = (k == 0 ? 1f : -1f) * px;
				Carre(taille, taille * 0.32f, z, new Color(255, 120, 30));
				Carre(taille * 0.4f, taille * 0.8f, z * 1.2f, new Color(255, 190, 60));
				Carre(taille * 0.45f, taille * 0.4f, z * 1.4f, new Color(255, 250, 200));
			}
			Vector3 couleur = effet.DiffuseColor;
			RasterizerState r = g.RasterizerState;
			effet.DiffuseColor = Vector3.One;
			g.RasterizerState = RasterizerState.CullNone;
			effet.CurrentTechnique.Passes[0].Apply();
			g.DrawUserPrimitives(PrimitiveType.TriangleList, Feu, 0, n / 3);
			g.RasterizerState = r;
			effet.DiffuseColor = couleur;
		}
	}
}
