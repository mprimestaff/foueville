using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ModLoader;
using TerraVoxel.Rendering;

namespace Foueville
{
	// HD Reshade ne connaît pas les objets tenus en vue F5, ni ceux des autres joueurs ou posés au sol : il leur mettait la brume du paysage derrière eux.
	// On les lui signale, comme il le fait lui-même pour les créatures.
	public class Brume : ModSystem
	{
		private delegate object OrigEnvoi(object soi, HeldMesh m);
		private delegate void OrigTrace(object soi, object modele, Matrix place);

		private static readonly ConditionalWeakTable<object, VertexBuffer> _points = new();
		private static Action<GraphicsDevice, object, int, int> _signaler;
		private static FieldInfo _effetCorps, _effetObjets, _ordre, _triangles;
		private static Texture2D _blanc;
		private static bool _enPanne;

		public override void PostSetupContent()
		{
			if (Main.dedServ || !ModLoader.TryGetMod("Terraria3DHDReshade", out Mod hd)) return;
			try
			{
				_signaler = hd.Code.GetType("Terraria3DHDReshade.VoxelWorld3D", true).GetMethod("NotePiece", Jeu.Tout).CreateDelegate<Action<GraphicsDevice, object, int, int>>();
				Type modele = typeof(HeldItemRenderer).GetNestedType("ItemModel", BindingFlags.NonPublic);
				_ordre = modele.GetField("Indices");
				_triangles = modele.GetField("TriangleCount");
				_effetCorps = typeof(EntityRenderer).GetField("_effect", Jeu.Tout);
				_effetObjets = typeof(SolidItemRenderer).GetField("_effect", Jeu.Tout);
				MonoModHooks.Add(typeof(HeldItemRenderer).GetMethod("Upload", Jeu.Tout), Envoi);
				MonoModHooks.Add(typeof(SolidItemRenderer).GetMethod("Draw", Jeu.Tout, new[] { modele, typeof(Matrix) }), Trace);
			}
			catch (Exception e) { _enPanne = true; Mod.Logger.Warn("Brume sur les objets : " + e.Message); }
		}

		public override void Unload()
		{
			Texture2D b = _blanc;
			(_blanc, _signaler) = (null, null);
			_points.Clear();
			if (b != null) Main.QueueMainThreadAction(b.Dispose);
		}

		private static object Envoi(OrigEnvoi orig, object soi, HeldMesh m)
		{
			object fait = orig(soi, m);
			if (_enPanne || m.Quads == 0) return fait;
			var p = new VertexPositionColorTexture[m.Quads * 4];
			for (int i = 0; i < p.Length; i++) p[i] = new VertexPositionColorTexture(m.Corners[i], m.Colours[i / 4], Vector2.Zero);
			var v = new VertexBuffer(Main.instance.GraphicsDevice, VertexPositionColorTexture.VertexDeclaration, p.Length, BufferUsage.WriteOnly);
			v.SetData(p);
			_points.AddOrUpdate(fait, v);
			return fait;
		}

		private static void Trace(OrigTrace orig, object soi, object modele, Matrix place)
		{
			orig(soi, modele, place);
			if (_enPanne || Portrait.EnPose || !_points.TryGetValue(modele, out VertexBuffer v) || v.IsDisposed) return;
			try
			{
				GraphicsDevice g = Main.instance.GraphicsDevice;
				object corps = Jeu.Lire(Jeu.Lire(Jeu.G, "_renderer"), "_entities");
				var e = (AlphaTestEffect)_effetCorps.GetValue(corps);
				var o = (BasicEffect)_effetObjets.GetValue(soi);
				if (_blanc == null) { _blanc = new Texture2D(g, 1, 1); _blanc.SetData(new[] { Color.White }); }
				var avant = (e.World, e.View, e.Projection, e.Texture, e.DiffuseColor, e.Alpha);
				(e.World, e.View, e.Projection, e.Texture, e.DiffuseColor, e.Alpha) = (place, o.View, o.Projection, _blanc, o.DiffuseColor, 1f);
				g.SetVertexBuffer(v);
				g.Indices = (IndexBuffer)_ordre.GetValue(modele);
				_signaler(g, corps, 0, (int)_triangles.GetValue(modele) / 2);
				(e.World, e.View, e.Projection, e.Texture, e.DiffuseColor, e.Alpha) = avant;
			}
			catch (Exception e) { _enPanne = true; Foueville.Moi.Logger.Warn("Brume sur les objets : " + e); }
		}
	}
}
