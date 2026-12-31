using System;
using System.Collections;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ModLoader;
using TerraVoxel.Rendering;
using TerraVoxel.World;

namespace Foueville
{
	// Le personnage de l'inventaire : le même modèle 3D qu'en jeu, avec le skin, l'armure et l'objet en main. Il suit la souris, comme dans Minecraft.
	public class Portrait : ModSystem
	{
		private const int L = 372, H = 390;
		private delegate Vector3 OrigLumiere(VoxelWorld monde, Vector3 ou, Vector3 jour);

		private static PlayerBody _corps;
		private static RenderTarget2D _image;
		private static bool _pose, _enPanne;
		public static bool EnPose => _pose;
		private static Rectangle _cadre;
		private static MethodInfo _debut, _dessin, _fin, _objets;
		private static float _tour = 0.5f, _tete;

		public override void Load()
		{
			if (Main.dedServ) return;
			Main.OnPreDraw += Rendre;
			Protection.Brancher(typeof(EntityRenderer), "LightAt", (Func<OrigLumiere, VoxelWorld, Vector3, Vector3, Vector3>)((orig, m, ou, jour) => _pose ? new Vector3(0.96f) : orig(m, ou, jour)), typeof(VoxelWorld), typeof(Vector3), typeof(Vector3));
		}

		public override void Unload()
		{
			Main.OnPreDraw -= Rendre;
			PlayerBody c = _corps; RenderTarget2D i = _image;
			(_corps, _image, _enPanne) = (null, null, false);
			Main.QueueMainThreadAction(() => { c?.Dispose(); i?.Dispose(); });
		}

		private static bool Voulu => Inventaire.Ouvert && !Main.gameMenu && !Main.LocalPlayer.dead && !_enPanne;

		// Faux si le modèle n'est pas prêt : l'inventaire montre alors l'image de Terraria.
		public static bool Dessiner(SpriteBatch sb, Rectangle cadre)
		{
			_cadre = cadre;
			if (!Voulu || _image == null || _image.IsDisposed || _image.IsContentLost) return false;
			sb.Draw(_image, new Rectangle(cadre.X + 2, cadre.Y + 2, cadre.Width - 4, cadre.Height - 4), Color.White);
			return true;
		}

		private static void Rendre(GameTime _)
		{
			if (!Voulu) return;
			GraphicsDevice g = Main.instance.GraphicsDevice;
			RenderTargetBinding[] avant = g.GetRenderTargets();
			object entites = null, soleil = null, vue = null;
			Type te = typeof(EntityRenderer);
			FieldInfo fs = te.GetField("Sun", Jeu.Tout), fv = te.GetField("View", Jeu.Tout);
			try
			{
				object rendu = Jeu.Lire(Jeu.G, "_renderer");
				entites = Jeu.Lire(rendu, "_entities");
				object solides = Jeu.Lire(rendu, "_solidItems");
				_debut ??= te.GetMethod("Begin", Jeu.Tout, new[] { typeof(Matrix), typeof(Matrix), typeof(Vector3), typeof(float), typeof(float) });
				_fin ??= te.GetMethod("End", Jeu.Tout, Type.EmptyTypes);
				_dessin ??= te.GetMethod("DrawSelfModelOnce", Jeu.Tout);
				_objets ??= solides.GetType().GetMethod("Held", Jeu.Tout);
				_corps ??= new PlayerBody(g);
				PlayerBody.Pose p = _corps.Get(Main.LocalPlayer, 0f, false, true);
				if (p?.Model == null) { _image?.Dispose(); _image = null; return; }
				if (_image == null || _image.IsDisposed)
					_image = new RenderTarget2D(g, L, H, false, SurfaceFormat.Color, DepthFormat.Depth24);

				// Souris au milieu : de trois quarts. Elle le fait tourner d'un côté ou de l'autre.
				float dx = _cadre.Width == 0 ? 0f : MathHelper.Clamp((Main.mouseX - _cadre.Center.X) / 260f, -1f, 1f), dy = _cadre.Width == 0 ? 0f : MathHelper.Clamp((Main.mouseY - _cadre.Center.Y) / 400f, -1f, 1f);
				_tour = MathHelper.Lerp(_tour, dx * 0.95f, 0.15f);
				_tete = MathHelper.Lerp(_tete, dy * 0.22f, 0.15f);
				bool parapluie = Main.LocalPlayer.HeldItem?.holdStyle == 2;
				float grand = parapluie ? 5.1f : 3.7f, milieu = parapluie ? 2.15f : 1.5f;
				p.Feet = Vector3.Zero;
				p.Facing = new Vector3(MathF.Sin(_tour), 0f, MathF.Cos(_tour));
				float loin = grand / 2f / MathF.Tan(0.2f);
				var oeil = new Vector3(0f, milieu - MathF.Sin(_tete) * loin, MathF.Cos(_tete) * loin);
				Matrix regard = Matrix.CreateLookAt(Vector3.Zero, new Vector3(0f, milieu, 0f) - oeil, Vector3.Up), proj = Matrix.CreatePerspectiveFieldOfView(0.4f, L / (float)H, 1f, 60f);

				(soleil, vue) = (fs.GetValue(entites), fv.GetValue(entites));
				fs.SetValue(entites, null);
				fv.SetValue(entites, null);
				_pose = true;
				g.SetRenderTarget(_image);
				g.Clear(Color.Transparent);
				var tenus = (IList)Jeu.Lire(entites, "InHands");
				var lueurs = (IList)Jeu.Lire(entites, "_handLights");
				tenus.Clear();
				_debut.Invoke(entites, new object[] { regard, proj, Vector3.Zero, 500f, 900f });
				_dessin.Invoke(entites, new object[] { p, Jeu.G.World, oeil, Vector3.One, Vector3.Zero, 1f, Vector3.One, false, false });
				_fin.Invoke(entites, null);
				solides.GetType().GetMethod("Begin", Jeu.Tout).Invoke(solides, new object[] { regard, proj, Vector3.Zero, 500f, 900f });
				_objets.Invoke(solides, new object[] { tenus });
				tenus.Clear();
				lueurs.Clear();
			}
			catch (Exception e)
			{
				_enPanne = true;
				Foueville.Moi.Logger.Warn("Portrait 3D : " + e);
			}
			finally
			{
				_pose = false;
				if (soleil != null) fs.SetValue(entites, soleil);
				if (vue != null) fv.SetValue(entites, vue);
				g.SetRenderTargets(avant);
			}
		}
	}
}
