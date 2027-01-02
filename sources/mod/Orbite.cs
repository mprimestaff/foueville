using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria.ModLoader;
using TerraVoxel.Physics;
using TerraVoxel.World;

namespace Foueville
{
	// Dans le jeu d'origine, un monstre va et vient sur une ligne qui passe par sa cible : un combat en deux dimensions.
	// Ici, tout le combat tourne doucement autour du joueur. Les distances et les attaques ne changent pas,
	// et une charge lancée reste droite : on peut toujours l'esquiver.
	public class Orbite : ModSystem
	{
		private delegate void OrigPas(Mobs m, VoxelWorld w, Vector3 pieds, float large, float haut, bool vivant, bool nuit, float dt);
		private delegate void HookPas(OrigPas orig, Mobs m, VoxelWorld w, Vector3 pieds, float large, float haut, bool vivant, bool nuit, float dt);
		private static readonly Dictionary<int, (float Tour, float Doux)> _chefs = new();
		private static int _pannes;

		public override void PostSetupContent() =>
			Protection.Brancher(typeof(Mobs), "Update", (HookPas)Pas, typeof(VoxelWorld), typeof(Vector3), typeof(float), typeof(float), typeof(bool), typeof(bool), typeof(float));

		private static void Pas(OrigPas orig, Mobs m, VoxelWorld w, Vector3 pieds, float large, float haut, bool vivant, bool nuit, float dt)
		{
			orig(m, w, pieds, large, haut, vivant, nuit, dt);
			if (!vivant || dt <= 0f || _pannes > 3) return;
			try { Tourner(m, w, pieds + new Vector3(0f, haut * 0.5f, 0f), Math.Min(dt, 0.1f)); }
			catch (Exception e) { if (++_pannes == 1) Foueville.Moi.Logger.Warn("Orbite : " + e); }
		}

		// Ceux qui restent à leur place : plantes accrochées, mur de chair, seigneur de la lune, rituel. D'un ver, seule la tête tourne : le corps la suit.
		private static bool Fixe(in MobKind k, Mob b) => b.LunarAnchor || b.Head != 0 || k.Family is MobFamily.Tethered or MobFamily.Passive or MobFamily.Bird
			|| (k.Flags & (MobFlags.Town | MobFlags.Critter | MobFlags.Peaceful)) != 0 || k.Id == Patron.Id || k.Id == Stagiaire.Id || k.Id == ChefDeService.Id || k.Id is 113 or 114 or 115 or 116 or 263 or 264 or 396 or 397 or 398 or 400 or 401 or 439 or 440 or 422 or 493 or 507 or 517 or 548 or 549;

		private static bool Marche(MobFamily f) => f is MobFamily.Walker or MobFamily.Hopper or MobFamily.Crawler or MobFamily.KingSlime or MobFamily.Caster;

		private static void Tourner(Mobs m, VoxelWorld w, Vector3 centre, float dt)
		{
			_chefs.Clear();
			for (int passe = 0; passe < 2; passe++) // les chefs d'abord, leurs mains et leurs morceaux ensuite, du même angle
				for (int i = 0; i < m.Count; i++)
				{
					Mob b = m[i];
					if (b.Dead || passe == 0 != (b.Leader == 0)) continue;
					MobKind k = m.KindAt(b.Kind);
					if (Fixe(in k, b) || b.State is MobState.Fleeing or MobState.Burrowed or MobState.Sitting) continue;
					Vector3 r = b.Position - centre;
					float plat = MathF.Sqrt(r.X * r.X + r.Z * r.Z);
					if (plat > 48f || plat < 0.05f && r.Y < 4f) continue;
					plat = MathF.Max(plat, 0.05f);
					bool ver = k.Family == MobFamily.Burrower, boss = (k.Flags & MobFlags.Boss) != 0, sol = Marche(k.Family) || k.Id is 245 or 668 or 657;
					float angle;
					if (b.Leader != 0 && _chefs.TryGetValue(b.Leader, out var chef))
						angle = chef.Tour;
					else
					{
						// Chacun a son sens, qu'il inverse de temps en temps : un groupe finit par encercler.
						float envie = MathF.Sin(b.Age * (boss ? 0.23f : 0.31f) + b.Serial * 2.399f);
						envie = MathF.Sign(envie) * MathF.Min(1f, MathF.Abs(envie) * 2.2f);
						float vite = MathF.Sqrt(b.Velocity.X * b.Velocity.X + b.Velocity.Z * b.Velocity.Z), calme = boss ? 1f - MathHelper.Clamp((vite - 15f) / 7f, 0f, 1f) : 1f - 0.6f * MathHelper.Clamp((vite - 14f) / 10f, 0f, 1f);
						if (b.State == MobState.Charging && boss) calme = 0f;
						if (ver) calme = MathHelper.Clamp((plat - 7f) / 6f, 0f, 1f); // il courbe son approche, puis fonce droit
						float pas = (sol ? boss ? 2.2f : 1.3f : boss ? 7f : 4.2f) * MathHelper.Clamp((plat - 1.6f) / 3f, 0f, 1f) * calme;
						angle = envie * MathF.Min(pas / plat, ver ? 0.4f : sol ? 0.35f : boss ? 0.55f : 0.8f) * dt;
						if (b.Leader == 0) _chefs[b.Serial] = (angle, calme);
					}
					// Un boss qui plane à la verticale ne se voit pas : il s'écarte, et attaque de biais.
					float ecart = 0f;
					if (boss && !sol && !ver && b.Leader == 0 && r.Y > 4f && plat < 11f && b.State != MobState.Charging && _chefs.TryGetValue(b.Serial, out var lui) && lui.Doux > 0.6f)
					{
						ecart = 15f * (1f - plat / 11f) * MathHelper.Clamp((r.Y - 4f) / 3f, 0f, 1f) * dt;
						if (plat < 0.6f) r = new Vector3(MathF.Cos(b.Serial * 2.4f + b.Age * 0.2f) * 0.6f, r.Y, MathF.Sin(b.Serial * 2.4f + b.Age * 0.2f) * 0.6f);
						float l = MathF.Sqrt(r.X * r.X + r.Z * r.Z);
						r += new Vector3(r.X / l, 0f, r.Z / l) * ecart;
					}
					if (MathF.Abs(angle) < 1e-6f && ecart == 0f) continue;
					float c = MathF.Cos(angle), s = MathF.Sin(angle);
					Vector3 n = centre + new Vector3(r.X * c - r.Z * s, r.Y, r.X * s + r.Z * c);
					int x = (int)MathF.Floor(n.X), z = (int)MathF.Floor(n.Z);
					if (sol)
					{
						int y = (int)MathF.Floor(b.Position.Y + 0.05f);
						if (w.IsSolid(x, y, z) || w.IsSolid(x, y + 1, z) || b.OnGround && !w.IsSolid(x, y - 1, z) || b.InWater) continue;
					}
					else
					{
						int y = (int)MathF.Floor(b.Position.Y + k.Height * 0.5f);
						if (w.IsSolid(x, y, z) && !w.IsSolid((int)MathF.Floor(b.Position.X), y, (int)MathF.Floor(b.Position.Z))) continue;
					}
					b.Position = n;
					Vector3 v = b.Velocity;
					b.Velocity = new Vector3(v.X * c - v.Z * s, v.Y, v.X * s + v.Z * c);
				}
		}
	}
}
