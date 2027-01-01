using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using TerraVoxel.Physics;
using TerraVoxel.Rendering;

namespace Foueville
{
	// Donne vie aux habitants par-dessus leurs animations : ils clignent des yeux, te suivent du regard, et leurs cheveux, capes et queues bougent.
	public class Vivants : ModSystem
	{
		private enum Sorte : byte { Rien, Buste, Tete, Cheveux, Cape, Queue, Plume, Oreille, Paupiere }
		private class Squelette { public int[] Parent; public Vector3[] Origine; public Sorte[] S; public Matrix[] Avant; }
		private class Vie { public float T, Cligne = 2f, Ferme, Pan, VPan, Cote, VCote, Regard, Hoche, Angle; public bool Connu; public int Vu; }

		private static readonly Dictionary<object, Squelette> _os = new();
		private static readonly Dictionary<int, Vie> _vies = new();
		private static Vie _lui;
		private static Mob _mob;
		private static float _dt;
		private static FieldInfo _bones, _now, _bloc;
		private static bool _panne;

		private delegate void OrigPose(EntityRenderer r, object gens, Mobs m, Mob mob, int id, float dt, float bas);
		private delegate bool OrigDessin(EntityRenderer r, object corps, Matrix place, Vector3 couleur, float opacite);

		public override void Load()
		{
			if (Main.dedServ && Environment.GetEnvironmentVariable("FV_TEST") == null) return;
			Assembly a = typeof(EntityRenderer).Assembly;
			Type gens = a.GetType("TerraVoxel.Rendering.TownFolk"), corps = typeof(EntityRenderer).GetMethod("DrawFolk", Jeu.Tout)?.GetParameters()[0].ParameterType;
			if (gens == null || corps == null) return;
			(_bones, _now, _bloc) = (gens.GetField("Bones", Jeu.Tout), gens.GetField("Now", Jeu.Tout), corps.GetField("Block", Jeu.Tout));
			Protection.Brancher(typeof(EntityRenderer), "PoseFolk", (Action<OrigPose, EntityRenderer, object, Mobs, Mob, int, float, float>)((orig, r, g, m, mob, id, dt, bas) =>
			{
				orig(r, g, m, mob, id, dt, bas);
				(_lui, _mob, _dt) = (null, null, 0f);
				if (mob == null || mob.Dead || !Reglages.Moi.Animations) return;
				if (!_vies.TryGetValue(mob.Serial, out Vie v))
				{
					if (_vies.Count > 200) _vies.Clear();
					_vies[mob.Serial] = v = new Vie { T = mob.Serial * 1.31f % 10f, Cligne = 1f + mob.Serial * 0.77f % 4f };
				}
				(_lui, _mob, _dt) = (v, mob, Math.Clamp(dt, 0f, 0.1f));
			}), gens, typeof(Mobs), typeof(Mob), typeof(int), typeof(float), typeof(float));
			Protection.Brancher(typeof(EntityRenderer), "DrawFolk", (Func<OrigDessin, EntityRenderer, object, Matrix, Vector3, float, bool>)Dessiner, corps, typeof(Matrix), typeof(Vector3), typeof(float));
		}

		public override void Unload() { _os.Clear(); _vies.Clear(); _lui = null; _mob = null; }
		public override void ClearWorld() => _vies.Clear();

		private static Squelette De(object gens)
		{
			if (_os.TryGetValue(gens, out Squelette s)) return s;
			var b = (Array)_bones.GetValue(gens);
			object[] l = b.Cast<object>().ToArray();
			return _os[gens] = new Squelette
			{
				Parent = l.Select(o => (int)Jeu.Lire(o, "Parent")).ToArray(),
				Origine = l.Select(o => (Vector3)Jeu.Lire(o, "Origin")).ToArray(),
				S = l.Select(o => (string)Jeu.Lire(o, "Name") switch
				{
					"torso" => Sorte.Buste, "head" => Sorte.Tete, "ponytail" => Sorte.Cheveux, "cape" or "coat_tail" or "vines" => Sorte.Cape, "tail" => Sorte.Queue,
					"feathers" or "hat_feather" or "plume" or "bow" => Sorte.Plume, "ear_right" or "ear_left" => Sorte.Oreille, Peuple.Paupieres => Sorte.Paupiere, _ => Sorte.Rien
				}).ToArray(),
				Avant = new Matrix[l.Length]
			};
		}

		// Avance la vie de l'habitant d'une image. Cible : où regarder, vue depuis lui (X à sa droite, Y en haut, Z devant), ou rien.
		private static void Avancer(Vie v, float dt, float vitesse, float angle, Vector3? cible)
		{
			v.T += dt;
			if ((v.Cligne -= dt) <= 0f) { v.Ferme = 0.13f; v.Cligne = (v.Vu++ * 7 + (int)(v.T * 13f)) % 5 == 0 ? 0.28f : 2.2f + (v.T * 3.7f + v.Vu) % 3.5f; }
			v.Ferme -= dt;
			float tourne = v.Connu && dt > 0f ? Math.Clamp(MathHelper.WrapAngle(angle - v.Angle) / dt, -8f, 8f) : 0f;
			(v.Angle, v.Connu) = (angle, true);
			float but = 0.16f * Math.Min(vitesse, 5f);
			v.VPan += ((but - v.Pan) * 70f - v.VPan * 9f) * dt;
			v.Pan = Math.Clamp(v.Pan + v.VPan * dt, -0.25f, 1.1f);
			v.VCote += ((-tourne * 0.07f - v.Cote) * 70f - v.VCote * 8f) * dt;
			v.Cote = Math.Clamp(v.Cote + v.VCote * dt, -0.7f, 0.7f);
			float y = 0f, h = 0f;
			if (cible is { } c)
			{
				float a = MathF.Atan2(c.X, c.Z), plat = MathF.Sqrt(c.X * c.X + c.Z * c.Z);
				if (Math.Abs(a) < 1.5f) (y, h) = (Math.Clamp(a, -0.95f, 0.95f), Math.Clamp(MathF.Atan2(c.Y, Math.Max(plat, 0.1f)), -0.5f, 0.5f));
			}
			else if (vitesse < 0.3f) y = 0.35f * MathF.Sin(v.T * 0.37f) * Math.Clamp(MathF.Sin(v.T * 0.9f) * 3f, -1f, 1f); // il regarde autour de lui
			float k = 1f - MathF.Exp(-5f * dt);
			v.Regard += (y - v.Regard) * k;
			v.Hoche += (h - v.Hoche) * k;
		}

		private static Matrix Autour(Vector3 o, Matrix m) => Matrix.CreateTranslation(-o) * m * Matrix.CreateTranslation(o);

		private static Matrix Geste(Sorte s, Vector3 o, Vie v, int i)
		{
			float t = v.T;
			switch (s)
			{
				case Sorte.Buste: return Autour(o, Matrix.CreateRotationX(0.012f * MathF.Sin(t * 1.9f)));
				case Sorte.Tete: return Autour(o, Matrix.CreateRotationX(-v.Hoche) * Matrix.CreateRotationY(v.Regard));
				case Sorte.Cheveux: return Autour(o, Matrix.CreateRotationX(Math.Max(-0.05f, v.Pan * 0.75f + 0.03f * MathF.Sin(t * 1.6f))) * Matrix.CreateRotationZ(v.Cote * 0.7f + 0.025f * MathF.Sin(t * 1.1f)));
				case Sorte.Cape: return Autour(o, Matrix.CreateRotationX(Math.Max(0f, v.Pan + 0.04f + 0.035f * MathF.Sin(t * 1.5f) + 0.07f * v.Pan * MathF.Sin(t * 9f))) * Matrix.CreateRotationZ(v.Cote * 0.5f));
				case Sorte.Queue: return Autour(o, Matrix.CreateRotationY(0.3f * MathF.Sin(t * 2.6f) + v.Cote) * Matrix.CreateRotationX(0.1f * MathF.Sin(t * 1.7f)));
				case Sorte.Plume: return Autour(o, Matrix.CreateRotationX(v.Pan * 0.3f + 0.04f * MathF.Sin(t * 2.2f)) * Matrix.CreateRotationZ(v.Cote * 0.35f + 0.03f * MathF.Sin(t * 1.7f + 1f)));
				case Sorte.Oreille: { float f = (t + i * 1.9f) % 5.3f; return f < 0.3f ? Autour(o, Matrix.CreateRotationZ(0.3f * MathF.Sin(f / 0.3f * MathF.Tau))) : Matrix.Identity; }
				case Sorte.Paupiere: return v.Ferme > 0f ? Matrix.Identity : Matrix.CreateScale(0f);
				default: return Matrix.Identity;
			}
		}

		private static bool Dessiner(OrigDessin orig, EntityRenderer r, object corps, Matrix place, Vector3 couleur, float opacite)
		{
			object gens = _bloc?.GetValue(corps);
			if (_panne || gens == null || gens.GetType() != _bones.DeclaringType || _now.GetValue(gens) is not Matrix[] now) return orig(r, corps, place, couleur, opacite);
			Squelette q = De(gens);
			if (q.Avant.Length != now.Length) return orig(r, corps, place, couleur, opacite);
			now.CopyTo(q.Avant, 0);
			try
			{
				if (_lui == null) // mort, ou animations coupées : les yeux restent ouverts
				{
					for (int i = 0; i < now.Length; i++) if (q.S[i] == Sorte.Paupiere) now[i] = Matrix.CreateScale(0f);
				}
				else
				{
					if (_dt > 0f) { Regarder(place, q); _dt = 0f; }
					for (int i = 0; i < now.Length; i++)
					{
						int p = q.Parent[i];
						// Ce qui bouge chez le parent entraîne l'enfant.
						Matrix local = p < 0 ? q.Avant[i] : q.Avant[i] * Matrix.Invert(q.Avant[p]);
						Matrix g = q.S[i] == Sorte.Rien ? local : Geste(q.S[i], q.Origine[i], _lui, i) * local;
						now[i] = p < 0 ? g : g * now[p];
					}
				}
				return orig(r, corps, place, couleur, opacite);
			}
			catch (Exception e) { _panne = true; Foueville.Moi.Logger.Warn("Habitants animés : " + e); return true; }
			finally { q.Avant.CopyTo(now, 0); }
		}

		private static void Regarder(Matrix place, Squelette q)
		{
			Vector3? cible = null;
			Vector3 moi = Jeu.G.Player.EyePosition, ecart = moi - _mob.Position;
			if (ecart.LengthSquared() < 9f * 9f)
			{
				int tete = Array.IndexOf(q.S, Sorte.Tete);
				Vector3 haut = tete < 0 ? Vector3.Zero : q.Origine[tete] + new Vector3(0f, 7f, 0f);
				// « place » est calculé depuis l'œil : l'œil du joueur y est donc à l'origine.
				cible = Vector3.Transform(Vector3.Zero, Matrix.Invert(place)) - haut;
			}
			float v = MathF.Sqrt(_mob.Velocity.X * _mob.Velocity.X + _mob.Velocity.Z * _mob.Velocity.Z);
			Avancer(_lui, _dt, v, MathF.Atan2(place.M31, place.M33), cible);
		}
	}
}
