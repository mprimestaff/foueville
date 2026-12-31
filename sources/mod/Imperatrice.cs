using System;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Physics;
using TerraVoxel.World;

namespace Foueville
{
	// 3D Terraria n'a pas écrit le combat de l'Impératrice de la lumière : elle restait figée et invulnérable. Le voici.
	public class Imperatrice : ModSystem
	{
		private const int Elle = NPCID.HallowBoss, Rayon = -1, Arc = -2, Lance = ProjectileID.EyeLaser;
		private static readonly int[] Couleurs = { ProjectileID.RubyBolt, ProjectileID.TopazBolt, ProjectileID.EmeraldBolt, ProjectileID.DiamondBolt, ProjectileID.SapphireBolt, ProjectileID.AmethystBolt };
		private delegate MobKind OrigSorte(int id);
		private delegate int OrigInscrire(Mobs m, Shots s, int id);
		private delegate void OrigBouger(Mobs m, VoxelWorld w, Mob b, in MobKind k, int i, float dt);
		private delegate void Bouger(OrigBouger orig, Mobs m, VoxelWorld w, Mob b, in MobKind k, int i, float dt);

		private class Combat { public int Pas, Teinte; public float T; public Vector3 Vise; }
		private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Mob, Combat> _combats = new();
		private static FieldInfo _centre, _vivant, _fuit;

		public override void Load()
		{
			_fuit = typeof(Mob).GetField("Fleeing", Jeu.Tout);
			(_centre, _vivant) = (typeof(Mobs).GetField("_centre", Jeu.Tout), typeof(Mobs).GetField("_alive", Jeu.Tout));
			Protection.Brancher(typeof(MobRoster), "KindFor", (Func<OrigSorte, int, MobKind>)((orig, id) =>
			{
				MobKind k = orig(id);
				if (id != Elle) return Renfort.Appliquer(k);
				k.Flags = (k.Flags | MobFlags.Boss) & ~(MobFlags.Invulnerable | MobFlags.Harmless | MobFlags.Shoots);
				(k.Family, k.HalfWidth, k.Height, k.Ground, k.Air, k.R20, k.KnockbackTaken) = (MobFamily.Floater, 1.4f, 4.6f, null, null, null, 0f);
				return Renfort.Appliquer(k);
			}), typeof(int));
			Protection.Brancher(typeof(MobRoster), "Register", (Func<OrigInscrire, Mobs, Shots, int, int>)((orig, m, s, id) =>
			{
				int n = orig(m, s, id);
				if (id == Elle && s != null)
					foreach (int p in Couleurs.Append(Lance))
					{
						ShotKind t = MobRoster.ShotFor(p);
						(t.HitsBlocks, t.Life, t.Radius, t.Move) = (false, p == Lance ? 2.2f : 4.5f, p == Lance ? 0.35f : 0.45f, ShotMove.Fly);
						(t.Gravity, t.Pierce, t.Bounces) = (0f, 1, 0);
						s.AddHostileKind(t);
					}
				return n;
			}), typeof(Mobs), typeof(Shots), typeof(int));
			Protection.Brancher(typeof(Mobs), "Move", (Bouger)Vivre, typeof(VoxelWorld), typeof(Mob), typeof(MobKind).MakeByRefType(), typeof(int), typeof(float));
		}

		private static void Vivre(OrigBouger orig, Mobs m, VoxelWorld w, Mob b, in MobKind k, int i, float dt)
		{
			if (k.Id != Elle) { orig(m, w, b, in k, i, dt); return; }
			Combat e = _combats.GetOrCreateValue(b);
			Vector3 joueur = (Vector3)_centre.GetValue(m), moi = b.Position + Vector3.Up * k.Height * 0.5f, vers = joueur - moi;
			bool vivant = (bool)_vivant.GetValue(m), fin = b.Life < k.Life / 2;
			b.OnGround = false;
			b.Angry = true;
			b.State = MobState.Moving;
			if (!vivant || (bool)_fuit.GetValue(b))
			{
				Aller(b, new Vector3(b.Velocity.X, 26f, b.Velocity.Z), dt * 2f, dt);
				return;
			}
			if (b.Phase == 0 && fin) (b.Phase, e.Pas, e.T) = (1, 0, -1.2f); // deuxième forme : une pause, puis plus vite
			float avant = e.T;
			e.T += dt * (b.Phase == 1 ? 1.35f : 1f);
			float t = e.T;
			int coup = e.Pas % (b.Phase == 1 ? 6 : 5);
			Vector3 plat = new(-vers.X, 0f, -vers.Z);
			plat = plat.LengthSquared() < 0.01f ? Vector3.UnitX : Vector3.Normalize(plat);
			Vector3 cote = new(-plat.Z, 0f, plat.X);
			bool Bat(float debut, float pas, int fois) // vrai à chaque battement, « fois » fois
			{
				int n = (int)MathF.Floor((t - debut) / pas);
				return n >= 0 && n < fois && (int)MathF.Floor((avant - debut) / pas) < n;
			}
			int degats = (int)(38 * (1f + 0.35f * k.Difficulty) * (Main.dayTime ? 2.5f : 1f)); // le jour, elle est enragée
			void Tirer(int quoi, Vector3 d, Vector3 v)
			{
				if (quoi < 0) quoi = Couleurs[e.Teinte++ % Couleurs.Length]; // tout l'arc-en-ciel, une couleur après l'autre
				if (m.Shots != null && m.Shots.TryHostileKind(quoi, out int s)) m.Shots.SpawnHostile(s, d, v, degats, Elle);
			}
			float duree;
			switch (coup)
			{
				case 0: // éclats en éventail, en flottant devant lui
					Planer(b, joueur + plat * 13f + cote * MathF.Sin(b.Age * 1.7f) * 6f + Vector3.Up * 5f, dt);
					if (Bat(0.5f, 0.16f, 13))
					{
						float a = MathF.Sin(t * 5f) * 0.45f;
						Vector3 d = Vector3.Normalize(vers);
						Tirer(Rayon, moi + d * 1.5f, Vector3.Transform(d, Matrix.CreateRotationY(a)) * 17f);
					}
					duree = 3.4f;
					break;
				case 1: // charge
				case 4:
					if (t < 0.8f)
					{
						Planer(b, joueur + plat * 15f + Vector3.Up * 0.5f, dt * 1.6f);
						e.Vise = Vector3.Normalize(vers);
					}
					else if (t < 1.7f) Aller(b, e.Vise * 34f, 1f, dt);
					else Aller(b, b.Velocity * 0.9f, 1f, dt);
					duree = 2.3f;
					break;
				case 2: // anneau d'arcs-en-ciel
					Planer(b, joueur + plat * 11f + Vector3.Up * 6f, dt);
					if (Bat(0.8f, 0.9f, b.Phase == 1 ? 3 : 2))
						for (int n = 0; n < 18; n++)
						{
							float a = (n + (int)(t / 0.9f) * 0.5f) * MathF.Tau / 18f;
							Vector3 d = new(MathF.Cos(a), 0f, MathF.Sin(a));
							Tirer(Arc, moi + d * 2f, d * 11f + Vector3.Up * vers.Y / Math.Max(6f, new Vector2(vers.X, vers.Z).Length()) * 11f);
						}
					duree = 3.2f;
					break;
				case 3: // lances éthérées, de tous les côtés
					Planer(b, joueur + plat * 14f + Vector3.Up * 9f, dt);
					if (Bat(0.6f, 0.2f, b.Phase == 1 ? 14 : 10))
					{
						float a = b.Age * 7.3f, h = 1f + 3f * MathF.Abs(MathF.Sin(b.Age * 3.1f));
						Vector3 d = joueur + new Vector3(MathF.Cos(a) * 15f, h, MathF.Sin(a) * 15f);
						Tirer(Lance, d, Vector3.Normalize(joueur - d) * 21f);
					}
					duree = 3.8f;
					break;
				default: // danse du soleil : des branches qui tournent
					Planer(b, joueur + plat * 9f + Vector3.Up * 2f, dt * 0.5f);
					if (Bat(0.8f, 0.14f, 20))
						for (int n = 0; n < 6; n++)
						{
							float a = n * MathF.Tau / 6f + t * 0.9f;
							Vector3 d = new(MathF.Cos(a), 0f, MathF.Sin(a));
							Tirer(Rayon, moi + d * 1.5f - Vector3.Up, d * 15f);
						}
					duree = 4f;
					break;
			}
			b.Heading = MathF.Atan2(vers.X, -vers.Z);
			if (e.T >= duree) (e.T, e.Pas) = (0f, e.Pas + 1);
		}

		private static void Planer(Mob b, Vector3 la, float dt)
		{
			Vector3 v = (la - b.Position) * 2.4f;
			if (v.Length() > 24f) v = Vector3.Normalize(v) * 24f;
			Aller(b, v, MathF.Min(1f, dt * 4f), dt);
		}

		private static void Aller(Mob b, Vector3 v, float part, float dt)
		{
			b.Velocity = Vector3.Lerp(b.Velocity, v, MathF.Min(1f, part));
			b.Position += b.Velocity * dt;
			b.Moved += b.Velocity.Length() * dt;
		}
	}
}
