using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Net.Game;
using TerraVoxel.Rendering;
using TerraVoxel.Rendering.PlayerModel;
using TerraVoxel.World;

namespace Foueville
{
	// S'accroupir se voit : buste penché, tête droite, jambes en arrière, comme sur Minecraft. Pour soi et pour les autres.
	public class Accroupi : ModSystem
	{
		private class Part { public float A; }
		private static readonly ConditionalWeakTable<PlayerBody.Pose, Part> Parts = new();
		private static float _a; // 0 debout, 1 accroupi, le temps de dessiner un joueur
		private static FieldInfo _corps, _pose, _posture;

		private delegate void OrigDessin(EntityRenderer r, PlayerBody.Pose p, VoxelWorld w, Vector3 oeil, Vector3 lumiere);
		private delegate PlayerBody.Pose OrigMoi(VoxelGame g, GraphicsDevice d);
		private delegate List<PlayerBody.Pose> OrigAutres(VoxelGame g, GraphicsDevice d, Vector3 oeil, float dt);
		private delegate Matrix OrigPlace(PlayerPoses p, PlayerSculpt.Piece piece, int corps, int jambes);
		private delegate UsePose.Placed OrigSolve(UseView u, PlayerPoses p, PlayerSculpt.ArmShape a);

		public override void Load()
		{
			if (Main.dedServ) return;
			_corps = typeof(VoxelGame).GetField("_netBodies", Jeu.Tout);
			_pose = typeof(PlayerBody).GetField("_pose", Jeu.Tout);
			Protection.Brancher(typeof(EntityRenderer), "DrawSelfModel", (Action<OrigDessin, EntityRenderer, PlayerBody.Pose, VoxelWorld, Vector3, Vector3>)((orig, r, p, w, oeil, l) =>
			{
				_a = p != null && Parts.TryGetValue(p, out Part x) ? x.A : 0f;
				try { orig(r, p, w, oeil, l); }
				finally { _a = 0f; }
			}), typeof(PlayerBody.Pose), typeof(VoxelWorld), typeof(Vector3), typeof(Vector3));
			Protection.Brancher(typeof(VoxelGame), "SelfPose", (Func<OrigMoi, VoxelGame, GraphicsDevice, PlayerBody.Pose>)((orig, g, d) =>
			{
				PlayerBody.Pose p = orig(g, d);
				if (p != null) Parts.GetOrCreateValue(p).A = Main.LocalPlayer.mount.Active || p.RideCard ? 0f : Math.Clamp(g.Player.CrouchDrop / 0.45f, 0f, 1f);
				return p;
			}), typeof(GraphicsDevice));
			Protection.Brancher(typeof(VoxelGame), "NetOtherPoses", (Func<OrigAutres, VoxelGame, GraphicsDevice, Vector3, float, List<PlayerBody.Pose>>)((orig, g, d, oeil, dt) =>
			{
				List<PlayerBody.Pose> l = orig(g, d, oeil, dt);
				if (l.Count > 0) Autres(g, dt);
				return l;
			}), typeof(GraphicsDevice), typeof(Vector3), typeof(float));
			Protection.Brancher(typeof(PlayerPoses), "Place", (Func<OrigPlace, PlayerPoses, PlayerSculpt.Piece, int, int, Matrix>)((orig, p, piece, c, j) => _a < 0.01f ? orig(p, piece, c, j) : orig(p, piece, c, j) * De(piece.Name, piece.Joint)), typeof(PlayerSculpt.Piece), typeof(int), typeof(int));
			Protection.Brancher(typeof(UsePose), "Solve", (Func<OrigSolve, UseView, PlayerPoses, PlayerSculpt.ArmShape, UsePose.Placed>)((orig, u, p, a) =>
			{
				UsePose.Placed r = orig(u, p, a);
				if (_a < 0.01f) return r;
				// L'objet en main suit : tout le haut du corps avance et descend d'un bloc.
				Matrix m = Matrix.CreateTranslation(Avance(new Vector3(0f, 25f, 0f)) - new Vector3(0f, 25f, 0f));
				(r.Near, r.NearLower, r.Far, r.FarLower) = (r.Near * m, r.NearLower * m, r.Far * m, r.FarLower * m);
				(r.Hand, r.At, r.Seen) = (Vector3.Transform(r.Hand, m), Vector3.Transform(r.At, m), Vector3.Transform(r.Seen, m));
				return r;
			}), typeof(UseView), typeof(PlayerPoses), typeof(PlayerSculpt.ArmShape));
		}

		private static void Autres(VoxelGame g, float dt)
		{
			if (NetGlue.Client?.Others is not { } autres || _corps?.GetValue(g) is not IDictionary tous) return;
			foreach (DictionaryEntry e in tous)
			{
				_posture ??= e.Value.GetType().GetField("Body", Jeu.Tout);
				if (!autres.TryGetValue((int)e.Key, out var s) || _posture?.GetValue(e.Value) is not PlayerBody corps || _pose?.GetValue(corps) is not PlayerBody.Pose p) continue;
				Part x = Parts.GetOrCreateValue(p);
				float but = (s.Flags & 8) != 0 && s.Mount < 0 ? 1f : 0f;
				x.A += (but - x.A) * (1f - MathF.Exp(-14f * Math.Clamp(dt, 0f, 0.1f)));
			}
		}

		// Mesures du modèle : 44 de haut, hanches à 11, cou à 26, épaules à 25. L'avant est vers +Z.
		private const float Penche = 0.45f, Descend = 2.5f, Recule = 3f;
		private static readonly Vector3 Hanches = new(0f, 11f, 0f);
		private static Matrix Haut => Matrix.CreateTranslation(-Hanches) * Matrix.CreateRotationX(Penche * _a) * Matrix.CreateTranslation(Hanches + new Vector3(0f, -Descend * _a, -Recule * _a * 0.5f));
		private static Vector3 Avance(Vector3 p) => Vector3.Transform(p, Haut);

		private static Matrix De(string nom, Vector3 joint)
		{
			if (nom.EndsWith("leg") || nom is "skirt" or "hung") return Matrix.CreateTranslation(0f, 0f, -Recule * _a);
			// La tête garde son regard, elle ne fait que suivre le cou.
			if (nom is "head" or "halo" or "hat") { var cou = new Vector3(0f, 26f, 0f); return Matrix.CreateTranslation(Avance(cou) - cou); }
			if (nom.EndsWith("arm") || nom is "shield" or "scepter")
				return Matrix.CreateTranslation(-joint) * Matrix.CreateRotationX(-Penche * 0.7f * _a) * Matrix.CreateTranslation(joint) * Haut;
			return Haut;
		}
	}
}
