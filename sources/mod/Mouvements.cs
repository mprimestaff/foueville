using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Net.Game;
using TerraVoxel.Rendering;
using TerraVoxel.Rendering.PlayerModel;
using TerraVoxel.World;

namespace Foueville
{
	// Branche l'allure sur les joueurs, soi-même et les autres. Le jeu n'avait que vingt poses figées, tirées de ses images 2D.
	public class Mouvements : ModSystem
	{
		private class Suivi { public readonly Allure A = new(); public Vector3 Avant; public bool Connu; public long Quand; public int Joueur = -1; }
		private static readonly ConditionalWeakTable<PlayerBody.Pose, Suivi> Parts = new();
		private static PlayerBody.Pose _p; // le joueur qu'on dessine
		private static System.Reflection.FieldInfo _noms;
		private static bool _vole;
		private static int _torche; // la torche dans la main gauche de celui qu'on dessine
		private static Matrix? _brasTorche;
		private static Vector3 _epauleG;
		private static Matrix Lever(Vector3 epaule) { _epauleG = epaule; Matrix m = Torche.Bras(epaule, _a?.Haut ?? Matrix.Identity, Main.GlobalTimeWrappedHourly); _brasTorche = m; return m; }
		private static Allure _a; // celle du joueur qu'on dessine, le temps de le dessiner
		private static FieldInfo _corps, _pose, _posture;

		private delegate void OrigDessin(EntityRenderer r, PlayerBody.Pose p, VoxelWorld w, Vector3 oeil, Vector3 lumiere);
		private delegate int OrigTetes(VoxelGame g, Rectangle r, float x, float z, float echelle, float taille, float a);
		private delegate PlayerBody.Pose OrigMoi(VoxelGame g, GraphicsDevice d);
		private delegate List<PlayerBody.Pose> OrigAutres(VoxelGame g, GraphicsDevice d, Vector3 oeil, float dt);
		private delegate Matrix OrigPlace(PlayerPoses p, PlayerSculpt.Piece piece, int corps, int jambes);
		private delegate UsePose.Placed OrigSolve(UseView u, PlayerPoses p, PlayerSculpt.ArmShape a);

		public override void Load()
		{
			if (Main.dedServ) return;
			Torche.Preparer();
			_corps = typeof(VoxelGame).GetField("_netBodies", Jeu.Tout);
			_pose = typeof(PlayerBody).GetField("_pose", Jeu.Tout);
			Protection.Brancher(typeof(EntityRenderer), "DrawSelfModel", (Action<OrigDessin, EntityRenderer, PlayerBody.Pose, VoxelWorld, Vector3, Vector3>)((orig, r, p, w, oeil, l) =>
			{
				(_a, _p, _torche, _brasTorche) = (null, p, 0, null);
				if (p != null && Parts.TryGetValue(p, out Suivi q) && q.Joueur is >= 0 and < 255 && Main.player[q.Joueur].GetModPlayer<SecondeMain>() is { Allumee: true } sm) _torche = sm.Type;
				if (Reglages.Moi.Animations && p != null && Parts.TryGetValue(p, out Suivi s) && s.Connu && p.Legs == LegHold.Frame && !p.RideCard && p.Seat == 0 && p.LiesToward == Vector3.Zero)
				{
					_a = s.A;
					Arme(s, p);
					_vole = s.A.Chute < 0.05f || s.Joueur is >= 0 and < 255 && Main.player[s.Joueur] is { } jo && jo.controlJump && jo.wingTime > 0f;
				}
				try
				{
					orig(r, p, w, oeil, l);
					if (_torche > 0 && _brasTorche is { } bt && p.Aura is not { Hidden: true }) Torche.Tenir(r, p, _torche, bt, _epauleG, oeil);
				}
				finally { (_a, _p, _torche) = (null, null, 0); }
			}), typeof(PlayerBody.Pose), typeof(VoxelWorld), typeof(Vector3), typeof(Vector3));
			Protection.Brancher(typeof(VoxelGame), "SelfPose", (Func<OrigMoi, VoxelGame, GraphicsDevice, PlayerBody.Pose>)((orig, g, d) =>
			{
				PlayerBody.Pose p = orig(g, d);
				if (p != null) Suivre(p, g.Player.Position, Main.LocalPlayer.mount.Active ? 0f : Math.Clamp(g.Player.CrouchDrop / 0.45f, 0f, 1f), Main.myPlayer);
				return p;
			}), typeof(GraphicsDevice));
			Protection.Brancher(typeof(VoxelGame), "NetOtherPoses", (Func<OrigAutres, VoxelGame, GraphicsDevice, Vector3, float, List<PlayerBody.Pose>>)((orig, g, d, oeil, dt) =>
			{
				List<PlayerBody.Pose> l = orig(g, d, oeil, dt);
				if (l.Count > 0) { Autres(g); Discrets(g); }
				return l;
			}), typeof(GraphicsDevice), typeof(Vector3), typeof(float));
			// La carte et la minicarte du jeu ne montrent pas les têtes des autres.
			Protection.Brancher(typeof(VoxelGame).Assembly.GetType("TerraVoxel.Core.MapPlayers"), "Draw", (Func<OrigTetes, VoxelGame, Rectangle, float, float, float, float, float, int>)((orig, g, r, x, z, e, t, a) => -1), typeof(VoxelGame), typeof(Rectangle), typeof(float), typeof(float), typeof(float), typeof(float), typeof(float));
			Protection.Brancher(typeof(PlayerPoses), "Place", (Func<OrigPlace, PlayerPoses, PlayerSculpt.Piece, int, int, Matrix>)Placer, typeof(PlayerSculpt.Piece), typeof(int), typeof(int));
			Protection.Brancher(typeof(UsePose), "Solve", (Func<OrigSolve, UseView, PlayerPoses, PlayerSculpt.ArmShape, UsePose.Placed>)Tenir, typeof(UseView), typeof(PlayerPoses), typeof(PlayerSculpt.ArmShape));
		}

		public override void PostUpdateInput() { if (!Main.dedServ && !Main.gameMenu && Jeu.Pret) Gestes.Peser(); }

		private static void Suivre(PlayerBody.Pose p, Vector3 ou, float accroupi, int joueur)
		{
			Suivi s = Parts.GetOrCreateValue(p);
			long t = Stopwatch.GetTimestamp();
			float dt = (t - s.Quand) / (float)Stopwatch.Frequency;
			if (s.Connu && dt < 0.002f) return; // déjà fait pour cette image
			Vector3 v = s.Connu && dt < 0.5f ? (ou - s.Avant) / dt : Vector3.Zero;
			if (v.LengthSquared() > 70f * 70f) v = Vector3.Zero; // téléporté
			if (!s.Connu) s.A.Graine = joueur * 1.37f;
			(s.Avant, s.Quand, s.Connu, s.Joueur) = (ou, t, true, joueur);
			s.A.Avancer(dt, v, p.Facing, p.InAir, accroupi);
		}

		// Accroupi, on n'a plus de pseudo au-dessus de la tête.
		private static void Discrets(VoxelGame g)
		{
			_noms ??= typeof(VoxelGame).GetField("_netNames", Jeu.Tout);
			if (NetGlue.Client?.Others is not { } autres || _noms?.GetValue(g) is not List<(Vector3, string, Color, int, int)> noms) return;
			foreach (var (id, s) in autres)
				if ((s.Flags & 8) != 0 && s.Mount < 0 && id is >= 0 and < 255 && Main.player[id].name is { } nom) noms.RemoveAll(n => n.Item2 == nom);
		}

		private static void Autres(VoxelGame g)
		{
			if (NetGlue.Client?.Others is not { } autres || _corps?.GetValue(g) is not IDictionary tous) return;
			foreach (DictionaryEntry e in tous)
			{
				_posture ??= e.Value.GetType().GetField("Body", Jeu.Tout);
				int j = (int)e.Key;
				if (!autres.TryGetValue(j, out var s) || _posture?.GetValue(e.Value) is not PlayerBody corps || _pose?.GetValue(corps) is not PlayerBody.Pose p) continue;
				// La position reçue du réseau avance par à-coups : on suit celle que le jeu lisse et affiche.
				Suivre(p, p.Feet, (s.Flags & 8) != 0 && s.Mount < 0 ? 1f : 0f, j);
			}
		}

		// Où en est le coup : l'angle de l'objet du jeu le dit, pour soi comme pour les autres.
		private static void Arme(Suivi s, PlayerBody.Pose p)
		{
			(s.A.Coup, s.A.Recul) = (-1f, 0f);
			if (p.Use is not { } u) return;
			if (u.Style == UsePose.Swing && float.IsNaN(u.Front))
			{
				float reste = 0.5f - (u.Turn + 0.3f) / 3.5f;
				int image = reste < 0.333f ? 3 : reste < 0.666f ? 2 : 1;
				if (reste is > -0.1f and < 1.1f && Math.Abs(image - u.BodyFrame) <= 1) s.A.Coup = Math.Clamp(1f - reste, 0f, 1f);
			}
			else if (u.Style == UsePose.Shoot && s.Joueur is >= 0 and < 255)
			{
				Player j = Main.player[s.Joueur];
				if (j.itemAnimation > 0 && j.itemAnimationMax > 0) { float k = Math.Clamp((j.itemAnimation / (float)j.itemAnimationMax - 0.55f) / 0.45f, 0f, 1f); s.A.Recul = k * k; }
			}
		}

		private static Matrix Placer(OrigPlace orig, PlayerPoses p, PlayerSculpt.Piece piece, int corps, int jambes)
		{
			if (piece.Name is "aile" or "aile en vol" or "cape" or "ballon" or "queue") return Forge.Placer(piece, _a, _vole);
			if (_torche > 0 && piece.Name == "far arm") return Lever(piece.Joint);
			if (_a == null) return orig(p, piece, corps, jambes);
			float s = piece.Joint.X < 0f ? -1f : 1f;
			switch (piece.Name)
			{
				case "near leg": return _a.Jambe(1f, piece.Joint);
				case "far leg": return _a.Jambe(-1f, piece.Joint);
				case "skirt": case "hung": return orig(p, piece, 0, 0) * Matrix.CreateTranslation(Vector3.Transform(new Vector3(0f, 11f, 0f), _a.Haut) - new Vector3(0f, 11f, 0f));
				case "head": case "halo": case "hat": return orig(p, piece, 0, 0) * _a.Tete;
				case "near arm": case "far arm": case "shield":
					// Un bras occupé (1 à 4) garde la pose du jeu, sinon il se balance.
					return corps is >= 1 and <= 4 ? orig(p, piece, corps, 0) * _a.Haut : orig(p, piece, 0, 0) * _a.Bras(s, piece.Joint);
				default: return orig(p, piece, corps is >= 1 and <= 4 ? corps : 0, 0) * _a.Haut;
			}
		}

		private static void Main_(UseView u, ref UsePose.Placed r)
		{
			if (_p == null || !u.Item || _p.Held.Count == 0) return;
			PlayerBody.HeldPicture h = _p.Held[0];
			if (h.Item <= 0 || h.Texture == null || h.Texture.IsDisposed || !ContentSamples.ItemsByType.TryGetValue(h.Item, out Item o)) return;
			bool manche = o.damage > 0 || o.pick > 0 || o.axe > 0 || o.hammer > 0 || o.fishingPole > 0;
			Poigne.Serrer(u, ref r, Poigne.Prise(h.Item, manche, () => { var px = new Color[h.Frame.Width * h.Frame.Height]; h.Texture.GetData(0, h.Frame, px, 0, px.Length); return (px, h.Frame.Width, h.Frame.Height); }), h.LowerLeft, h.UpperLeft, h.LowerRight);
		}

		// Le bras qui tient l'objet, et l'objet avec lui.
		private static UsePose.Placed Tenir(OrigSolve orig, UseView u, PlayerPoses p, PlayerSculpt.ArmShape bras)
		{
			if (_a == null) { UsePose.Placed q = orig(u, p, bras); Main_(u, ref q); Gauche(u, ref q, bras); return q; }
			int image = u.BodyFrame;
			bool marche = image is 0 or >= 5; // les pas du jeu en 2D faisaient sauter le bras
			if (marche && float.IsNaN(u.Front)) u.BodyFrame = 0;
			UsePose.Placed r;
			try { r = orig(u, p, bras); }
			finally { u.BodyFrame = image; }
			Main_(u, ref r);
			Vector3 ep = bras.Shoulder;
			void Devant(Matrix m)
			{
				(r.Near, r.NearLower) = (r.Near * m, r.NearLower * m);
				(r.Hand, r.At) = (Vector3.Transform(r.Hand, m), Vector3.Transform(r.At, m));
			}
			if (_a.Coup >= 0f)
			{
				float pris = p.NearArm[Math.Clamp(image, 0, 19)], a = Allure.BrasDuCoup(_a.Coup, p.NearArm[1], p.NearArm[2], p.NearArm[3]);
				Devant(Matrix.CreateTranslation(-ep) * Matrix.CreateRotationX(pris - a) * Matrix.CreateTranslation(ep));
			}
			else if (_a.Recul > 0f) Devant(Matrix.CreateTranslation(-ep) * Matrix.CreateRotationX(-0.22f * _a.Recul) * Matrix.CreateTranslation(ep + new Vector3(0f, 0.4f, -1.6f) * _a.Recul));
			else if (marche && float.IsNaN(u.Front) && u.Style == 0) Devant(_a.Balance(1f, ep));
			if (float.IsNaN(u.Back) && !r.FarBent && marche | _a.Coup >= 0f)
			{
				var gauche = new Vector3(-ep.X, ep.Y, ep.Z);
				Matrix m = _a.Balance(-1f, gauche);
				(r.Far, r.FarLower) = (r.Far * m, r.FarLower * m);
			}
			// Une arme qui vise reste droite : elle suit l'épaule sans tourner. Le reste suit tout le buste.
			Matrix h = _a.Haut;
			if (u.Style == UsePose.Shoot || u.Points) h = Matrix.CreateTranslation(Vector3.Transform(ep, h) - ep);
			else if (_a.Coup >= 0f) r.Ahead = Vector3.Normalize(Vector3.TransformNormal(r.Ahead, h));
			(r.Near, r.NearLower, r.Far, r.FarLower) = (r.Near * h, r.NearLower * h, r.Far * h, r.FarLower * h);
			(r.Hand, r.At) = (Vector3.Transform(r.Hand, h), Vector3.Transform(r.At, h));
			Gauche(u, ref r, bras);
			return r;
		}

		// Une arme à deux mains garde les deux mains : la torche ne se montre qu'avec un bras libre.
		private static void Gauche(UseView u, ref UsePose.Placed r, PlayerSculpt.ArmShape bras)
		{
			if (_torche <= 0 || !float.IsNaN(u.Back) || r.FarBent) return;
			r.Far = r.FarLower = Lever(new Vector3(-bras.Shoulder.X, bras.Shoulder.Y, bras.Shoulder.Z));
		}
	}
}
