using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Net.Game;
using TerraVoxel.Physics;

namespace Foueville
{
	// 3D Terraria ne gère pas les coups entre joueurs : on les ajoute, pour les guerres seulement.
	public class Combat : ModSystem
	{
		private delegate void OrigCoup(VoxelGame jeu, Player j, Item o, float portee, float repos, HashSet<int> touches, bool encore);
		private static readonly Dictionary<(int, int), uint> _touches = new();

		public override void Load()
		{
			if (!Main.dedServ)
				Protection.Brancher(typeof(VoxelGame), "SwingAt", Coup, typeof(Player), typeof(Item), typeof(float), typeof(float), typeof(HashSet<int>), typeof(bool));
		}

		private static bool Actif => Jeu.Pret && Main.netMode == NetmodeID.MultiplayerClient && NetGlue.Client?.Others != null && Factions.Guerres.Count > 0 && Factions.Mienne != null;

		private static void Coup(OrigCoup orig, VoxelGame jeu, Player j, Item o, float portee, float repos, HashSet<int> touches, bool encore)
		{
			orig(jeu, j, o, portee, repos, touches, encore);
			if (!Actif)
				return;
			Vector3 oeil = jeu.Player.EyePosition, regard = jeu.Player.LookDirection;
			foreach (var (id, s) in NetGlue.Client.Others)
			{
				Vector3 v = new Vector3(s.X, s.Y + 1f, s.Z) - oeil;
				float d = v.Length();
				if (d > portee + 0.4f || d > 1f && Vector3.Dot(v / d, regard) < 0.6f || !Factions.Ennemi(id) || Mur(oeil, v, d))
					continue;
				Toucher(id, -1, Math.Max(1, (int)(j.GetWeaponDamage(o) * Main.rand.NextFloat(0.9f, 1.1f))), regard, j.GetWeaponKnockback(o), Math.Max(12, (uint)(repos * 60f)));
			}
		}

		private static bool Mur(Vector3 de, Vector3 v, float d)
		{
			for (float k = 0.5f; k < d - 0.5f; k += 0.25f)
			{
				var (x, y, z) = Jeu.Bloc(de + v / d * k);
				if (Jeu.G.World.IsSolid(x, y, z))
					return true;
			}
			return false;
		}

		private static void Toucher(int id, int tir, int degats, Vector3 sens, float force, uint repos)
		{
			if (_touches.TryGetValue((id, tir), out uint t) && Main.GameUpdateCount - t < repos)
				return;
			_touches[(id, tir)] = Main.GameUpdateCount;
			sens.Y = 0;
			if (sens.LengthSquared() > 0.001f)
				sens.Normalize();
			Factions.Frapper(id, degats, sens * Math.Clamp(force, 0f, 12f) * 0.8f + Vector3.Up * 2f);
			Banc.Noter($"coup sur {id} : {degats}");
		}

		public override void PostUpdateEverything()
		{
			if (Main.dedServ || !Actif)
			{
				if (_touches.Count > 0)
					_touches.Clear();
				return;
			}
			Shots tirs = Jeu.G.Shots;
			for (int i = 0; i < tirs.Count; i++)
			{
				Shot t = tirs[i];
				ShotKind k = tirs.KindAt(t.Kind);
				if (k.Hostile || t.Damage <= 0)
					continue;
				Vector3 b = t.Position, a = b - t.Velocity / 60f, ab = b - a;
				foreach (var (id, s) in NetGlue.Client.Others)
				{
					var milieu = new Vector3(s.X, s.Y + 0.95f, s.Z);
					float u = ab.LengthSquared() < 1e-6f ? 1f : Math.Clamp(Vector3.Dot(milieu - a, ab) / ab.LengthSquared(), 0f, 1f);
					Vector3 e = a + ab * u - milieu;
					e.Y = Math.Max(0f, Math.Abs(e.Y) - 0.6f);
					float r = 0.45f + Math.Max(k.Radius, 0.1f);
					if (e.LengthSquared() < r * r && Factions.Ennemi(id))
						Toucher(id, t.Serial, t.Damage, t.Velocity, t.Knockback, 60);
				}
			}
		}

		public static void Subir(int par, int degats, Vector3 v)
		{
			string qui = Main.player[par].name;
			var raison = PlayerDeathReason.ByCustomReason(NetworkText.FromLiteral($"{Main.LocalPlayer.name} a été vaincu par {qui}."));
			Jeu.Methode(typeof(VoxelGame), "ApplyPlayerHit", typeof(Player), typeof(int), typeof(Vector3), typeof(PlayerDeathReason), typeof(int), typeof(bool), typeof(bool))
				.Invoke(Jeu.G, new object[] { Main.LocalPlayer, degats, v, raison, v.X < 0 ? -1 : 1, false, true });
			Banc.Noter($"touche par {qui} : {degats}, vie {Main.LocalPlayer.statLife}");
		}
	}
}
