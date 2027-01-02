using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Physics;
using TerraVoxel.Rendering;
using TerraVoxel.World;

namespace Foueville
{
	// Le Grand Patron : le boss de Foueville, après le Seigneur de la Lune. Un robot géant en costume, avec le chapeau de paille MiniCorp.
	// Celui qui héberge fait vivre le boss : ses déplacements, ses tirs, l'attaque en cours (Step), son avancée (Timer) et un réglage (Aim).
	// Les grands pièges (mains, horloge, sol, cercles) se déduisent de ces trois valeurs : chaque joueur les dessine et vérifie lui-même s'il est touché.
	[Autoload(false)]
	[AutoloadBossHead]
	public class Patron : ModNPC
	{
		public static int Id = -1;
		public override string Texture => "Foueville/Images/Patron";
		public override string BossHeadTexture => "Foueville/Images/PatronTete";
		public override LocalizedText DisplayName => Language.GetOrRegister("Mods.Foueville.Patron.Nom", () => "Le Grand Patron");

		public override void SetStaticDefaults()
		{
			Main.npcFrameCount[Type] = 1;
			NPCID.Sets.ImmuneToRegularBuffs[Type] = true;
		}

		public override void SetDefaults()
		{
			(NPC.width, NPC.height, NPC.lifeMax, NPC.damage, NPC.defense) = (96, 176, 240000, 95, 55);
			(NPC.boss, NPC.noGravity, NPC.noTileCollide, NPC.knockBackResist, NPC.npcSlots, NPC.aiStyle) = (true, true, true, 0f, 20f, -1);
			(NPC.HitSound, NPC.DeathSound) = (SoundID.NPCHit4, SoundID.NPCDeath14);
		}
	}

	// Ses stagiaires : de petits robots qui foncent sur tout le monde.
	[Autoload(false)]
	public class Stagiaire : ModNPC
	{
		public static int Id = -1;
		public override string Texture => "Foueville/Images/Stagiaire";
		public override LocalizedText DisplayName => Language.GetOrRegister("Mods.Foueville.Patron.Stagiaire", () => "Stagiaire");
		public override void SetStaticDefaults() => Main.npcFrameCount[Type] = 1;

		public override void SetDefaults()
		{
			(NPC.width, NPC.height, NPC.lifeMax, NPC.damage, NPC.defense) = (26, 34, 1400, 60, 20);
			(NPC.noGravity, NPC.noTileCollide, NPC.knockBackResist, NPC.aiStyle) = (true, true, 0.3f, -1);
			(NPC.HitSound, NPC.DeathSound) = (SoundID.NPCHit4, SoundID.NPCDeath44);
		}
	}

	public abstract class TirDuPatron : ModProjectile
	{
		public override string Texture => "Foueville/Images/PatronTir";
		public override void SetDefaults()
		{
			(Projectile.width, Projectile.height, Projectile.hostile, Projectile.tileCollide, Projectile.timeLeft, Projectile.aiStyle) = (16, 16, true, false, 300, -1);
		}
	}
	public class PixelCyan : TirDuPatron { }
	public class PixelRose : TirDuPatron { }
	public class Dossier : TirDuPatron { }
	public class ChapeauLance : TirDuPatron { }

	public class CombatDuPatron : ModSystem
	{
		// Les attaques, par leur numéro (Step).
		public const int Arrive = 0, Pixels = 1, Poing = 2, Dossiers = 3, Chapeau = 4, OpenSpace = 5, Stagiaires = 6, Deadline = 7, Bug = 8, Colere = 9, Mains = 10, Horloge = 11, SolPiege = 12, Vire = 13, Pause = 14, Final = 15, Agonie = 16, EnDeux = 17;
		private static readonly int[][] Programme =
		{
			new[] { Pixels, Mains, Poing, EnDeux, Pause, SolPiege, Stagiaires, Dossiers, Mains, EnDeux, Poing, OpenSpace, Pause },
			new[] { EnDeux, Horloge, Chapeau, Vire, Pause, Mains, SolPiege, EnDeux, Poing, Stagiaires, Horloge, Pause, Dossiers, EnDeux, Vire, Mains },
			new[] { Bug, EnDeux, Horloge, EnDeux, Poing, Mains, Pause, Vire, EnDeux, SolPiege, Deadline, EnDeux, Chapeau, Mains, Pause, Horloge, EnDeux, Poing, SolPiege }
		};
		public const float Rayon = 35f, Grand = 11f, DureeArrivee = 10.4f, DureeFinal = 33f, DureeDeux = 13.4f; // la salle, et sa taille à lui

		private delegate MobKind OrigSorte(int id);
		private delegate int OrigInscrire(Mobs m, Shots s, int id);
		private delegate void OrigBouger(Mobs m, VoxelWorld w, Mob b, in MobKind k, int i, float dt);
		private delegate void Bouger(OrigBouger orig, Mobs m, VoxelWorld w, Mob b, in MobKind k, int i, float dt);
		private delegate bool OrigReste(Mobs m, VoxelWorld w, Mob b, in MobKind k, float d, float dt);
		private delegate bool Reste(OrigReste orig, Mobs m, VoxelWorld w, Mob b, in MobKind k, float d, float dt);
		private delegate bool OrigPart(Mobs m, VoxelWorld w, Mob b, in MobKind k, int x, int z, float dt);
		private delegate bool Part(OrigPart orig, Mobs m, VoxelWorld w, Mob b, in MobKind k, int x, int z, float dt);
		private delegate int OrigBlesser(Mobs m, int i, int degats, int crit, float recul, Vector3 pousse, float immunite, float force, int perce, bool herbe, bool poison);

		private class Combat
		{
			public int Pas, Pauses, Dite = -1, Plats, Pique = -1, MotMort, Trou, Mot = -1, Vise, Frappe = -1; public float T, Muet, Vide, Parole = 9f, Reserve; public Vector3 Regard, Centre, Lance; public bool Pret, Fin, Parti; public double Debut;
			public readonly List<int> Vires = new();
			public readonly Dictionary<int, long> Degats = new();
			public readonly Dictionary<int, int> Morts = new();
			public readonly HashSet<int> Couches = new();
		}
		private static readonly ConditionalWeakTable<Mob, Combat> _combats = new();
		private static Combat _dernier;
		private const float Patience = 20f;
		private static (Mobs M, int Serie) _aRetirer;
		private static FieldInfo _centre, _vivant, _fuit;
		internal static FieldInfo Etape, Temps, Cible;

		public static Vector3 Arene; // le centre, au sol
		public static bool Revanche; // il a déjà été battu : il revient plus dur, et sans pause
		public static uint AreneVue;
		public static long Envoyes; // pour le banc
		internal static bool Essai;
		internal static float Cadence = 1f;

		public static int Tir(int n) => n switch { 0 => ModContent.ProjectileType<PixelCyan>(), 1 => ModContent.ProjectileType<PixelRose>(), 2 => ModContent.ProjectileType<Dossier>(), _ => ModContent.ProjectileType<ChapeauLance>() };

		public override void Load()
		{
			BindingFlags f = Jeu.Tout;
			(_fuit, Etape, Temps, Cible) = (typeof(Mob).GetField("Fleeing", f), typeof(Mob).GetField("Step", f), typeof(Mob).GetField("Timer", f), typeof(Mob).GetField("Aim", f));
			(_centre, _vivant) = (typeof(Mobs).GetField("_centre", f), typeof(Mobs).GetField("_alive", f));
			Protection.Brancher(typeof(MobRoster), "KindFor", (Func<OrigSorte, int, MobKind>)((orig, id) =>
			{
				MobKind k = orig(id);
				if (id == Patron.Id)
				{
					k.Flags = (k.Flags | MobFlags.Boss) & ~(MobFlags.Invulnerable | MobFlags.Harmless | MobFlags.Shoots | MobFlags.Peaceful);
					(k.Family, k.HalfWidth, k.Height, k.Ground, k.Air, k.R20, k.KnockbackTaken, k.Group) = (MobFamily.Floater, 2.4f, Grand, null, null, null, 0f, id);
					(k.HitHalf, k.HitHigh, k.HitCentred) = (3.4f, 10.5f, false);
					return Renfort.Appliquer(k);
				}
				if (id == ChefDeService.Id)
				{
					k.Flags &= ~(MobFlags.Invulnerable | MobFlags.Harmless | MobFlags.Shoots | MobFlags.Peaceful | MobFlags.Boss);
					(k.Family, k.HalfWidth, k.Height, k.Ground, k.Air, k.R20, k.KnockbackTaken) = (MobFamily.Floater, 1.6f, 4.6f, null, null, null, 0f);
				}
				if (id == Stagiaire.Id)
				{
					k.Flags &= ~(MobFlags.Invulnerable | MobFlags.Harmless | MobFlags.Shoots | MobFlags.Peaceful | MobFlags.Boss);
					(k.Family, k.HalfWidth, k.Height, k.Ground, k.Air, k.R20) = (MobFamily.Floater, 0.75f, 2.1f, null, null, null);
				}
				return k;
			}), typeof(int));
			Protection.Brancher(typeof(MobRoster), "Register", (Func<OrigInscrire, Mobs, Shots, int, int>)((orig, m, s, id) =>
			{
				int n = orig(m, s, id);
				if (id != Patron.Id && id != ChefDeService.Id || s == null) return n;
				if (id == Patron.Id) orig(m, s, Stagiaire.Id);
				for (int i = 0; i < 4; i++)
				{
					if (s.TryHostileKind(Tir(i), out _)) continue;
					ShotKind t = MobRoster.ShotFor(Tir(i));
					(t.Hostile, t.HitsBlocks, t.Life, t.Radius, t.Move, t.Gravity, t.Pierce, t.Bounces) = (true, false, i == 2 ? 2.4f : i == 3 ? 0.95f : 4f, i == 2 ? 0.55f : i == 3 ? 1.9f : 0.42f, ShotMove.Fly, 0f, 1, 0);
					s.AddHostileKind(t);
				}
				return n;
			}), typeof(Mobs), typeof(Shots), typeof(int));
			if (!Main.dedServ) Protection.Brancher(typeof(TerraVoxel.Core.VoxelGame), "BossTrack", (Func<Func<int, int>, int, int>)((orig, id) => id == Patron.Id ? PatronScene.Musique() : orig(id)), typeof(int));
			// Ceux de la tour et du rachat ne repartent pas tout seuls.
			Protection.Brancher(typeof(Mobs), "StaysActive", (Reste)((OrigReste orig, Mobs m, VoxelWorld w, Mob b, in MobKind k, float d, float dt) => Ascenseurs.EstA(b) || Rachat.EstA(b) || orig(m, w, b, in k, d, dt)), typeof(VoxelWorld), typeof(Mob), typeof(MobKind).MakeByRefType(), typeof(float), typeof(float));
			Protection.Brancher(typeof(Mobs), "Leaves", (Part)((OrigPart orig, Mobs m, VoxelWorld w, Mob b, in MobKind k, int x, int z, float dt) => !Ascenseurs.EstA(b) && !Rachat.EstA(b) && orig(m, w, b, in k, x, z, dt)), typeof(VoxelWorld), typeof(Mob), typeof(MobKind).MakeByRefType(), typeof(int), typeof(int), typeof(float));
			Protection.Brancher(typeof(Mobs), "Move", (Bouger)Vivre, typeof(VoxelWorld), typeof(Mob), typeof(MobKind).MakeByRefType(), typeof(int), typeof(float));
			Protection.Brancher(typeof(Mobs), "Hurt", (Func<OrigBlesser, Mobs, int, int, int, float, Vector3, float, float, int, bool, bool, int>)Blesser, typeof(int), typeof(int), typeof(int), typeof(float), typeof(Vector3), typeof(float), typeof(float), typeof(int), typeof(bool), typeof(bool));
			Protection.Brancher(typeof(TerraVoxel.Net.NetMobServer), "Hit", (Action<Action<TerraVoxel.Net.NetMobServer, int, BinaryReader>, TerraVoxel.Net.NetMobServer, int, BinaryReader>)((orig, s, qui, r) => { _qui = qui; try { orig(s, qui, r); } finally { _qui = -1; } }), typeof(int), typeof(BinaryReader));
		}

		public override void ClearWorld() { AreneVue = 0; _dernier = null; PatronDessin.Oublier(); PatronPieges.Oublier(); PatronScene.Oublier(); }

		// ---- Ses points de vie ----

		private static double Maintenant => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
		private static int _qui = -1;

		// Chaque phase se joue : au-delà d'un certain rythme les coups portent moins, et il ne peut pas mourir avant la clôture des comptes.
		private static int Blesser(OrigBlesser orig, Mobs m, int i, int degats, int crit, float recul, Vector3 pousse, float immunite, float force, int perce, bool herbe, bool poison)
		{
			if (Main.netMode == NetmodeID.MultiplayerClient || Patron.Id < 0 || i < 0 || i >= m.Count || m.KindOf(m[i]).Id != Patron.Id) return orig(m, i, degats, crit, recul, pousse, immunite, force, perce, herbe, poison);
			Mob b = m[i];
			Combat e = _combats.GetOrCreateValue(b);
			int coup = (int)Etape.GetValue(b), max = m.KindOf(b).Life, avant = b.Life;
			if (coup != Agonie)
			{
				if (coup == Pause) force *= 1.6f;
				if (e.Reserve < max * 0.004f) force *= 0.18f;
				int reste = avant - (int)(max * 0.02f);
				if (reste <= 1) return 0;
				float fort = degats * force * 2.4f; // un critique double, et le hasard ajoute 15 %
				if (fort > reste) { degats = Math.Max(1, (int)(reste / 2.4f)); (force, crit) = (1f, 0); }
			}
			int r = orig(m, i, degats, crit, recul, pousse, immunite, force, perce, herbe, poison);
			int fait = Math.Max(0, avant - Math.Max(0, b.Life));
			e.Reserve -= fait;
			int qui = Main.netMode == NetmodeID.Server ? _qui : Main.myPlayer;
			if (qui >= 0 && fait > 0) { e.Degats.TryGetValue(qui, out long d); e.Degats[qui] = d + fait; }
			return r;
		}

		// ---- Ceux qui se battent ----

		internal static IEnumerable<(int Id, Vector3 Pied, bool Debout)> Presents()
		{
			if (!Main.dedServ) { if (Jeu.Pret) yield return (Main.myPlayer, Jeu.Pos, !Main.LocalPlayer.dead); yield break; }
			for (int i = 0; i < 255; i++)
				if (Main.player[i].active && Factions.PosServeur(i) is { } p) yield return (i, p, !Main.player[i].dead);
		}

		private static List<(int Id, Vector3 Pied)> Dedans(Mobs m, Vector3 centre)
		{
			var l = Presents().Where(p => p.Debout && Vector3.Distance(p.Pied, centre) < 62f).Select(p => (p.Id, p.Pied)).ToList();
			if (l.Count == 0 && Essai) l.AddRange(m.Players.Select(p => (-1, p)));
			return l;
		}

		private static Vector3? PiedDe(List<(int Id, Vector3 Pied)> l, int id) { foreach (var q in l) if (q.Id == id) return q.Pied; return null; }
		private static string Nom(int id) => id >= 0 && id < 255 ? Main.player[id].name : "Stagiaire";

		// ---- Le combat ----

		private static void Vivre(OrigBouger orig, Mobs m, VoxelWorld w, Mob b, in MobKind k, int i, float dt)
		{
			if (k.Id == Stagiaire.Id) { Petit(m, b, in k, dt * Ascenseurs.Vite(b)); Ascenseurs.Garder(b); if (Rachat.EstA(b) && b.Position.Y < Etat.Sol + 1.2f) b.Position = new Vector3(b.Position.X, Etat.Sol + 1.2f, b.Position.Z); return; }
			if (k.Id == ChefDeService.Id) { Chef(m, b, in k, dt); return; }
			if (k.Id != Patron.Id) { orig(m, w, b, in k, i, k.Id == NPCID.DukeFishron ? dt * 0.68f : dt); return; } // le duc fonçait trop vite pour qu'on le voie venir en 3D
			Combat e = _combats.GetOrCreateValue(b);
			Vector3 joueur = (Vector3)_centre.GetValue(m);
			bool vivant = (bool)_vivant.GetValue(m);
			(b.OnGround, b.Angry, b.State) = (false, true, MobState.Moving);
			int phase = Math.Clamp(b.Phase, 0, 2), coup = (int)Etape.GetValue(b);
			if (!e.Pret)
			{
				_dernier = e;
				Revanche = Etat.PatronBattu;
				(e.Pret, e.Centre, e.T, e.Debut) = (true, Siege.Debout && !Essai ? Siege.Centre : joueur - Vector3.Up * 1.3f, 0f, Maintenant);
				b.Position = e.Centre + Vector3.Up * 80f;
				coup = Arrive;
				OuvrirArene(e.Centre);
			}
			List<(int Id, Vector3 Pied)> la = Dedans(m, e.Centre);
			Compter(e);
			if (la.Count == 0 && coup is not (Arrive or Final or Agonie) || la.Count == 0 && coup is Final or Agonie && !Essai && (e.Vide > 0f || e.T > 0.5f))
			{
				// Plus personne debout : il attend un peu ceux qui reviennent, puis il s'en va.
				b.Shielded = true;
				float vide = e.Vide += dt;
				if (vide < Patience) { Planer(b, e.Centre + Vector3.Up * 2f, dt, 12f); if (vide - dt <= 0f) PatronScene.Dire("vide"); Etape.SetValue(b, Pause); Temps.SetValue(b, 3.95f); return; }
				if (!e.Parti) { e.Parti = true; PatronScene.Dire("parti"); }
				Aller(b, Vector3.Up * 30f, dt * 2f, dt);
				if (vide > Patience + 4f) _aRetirer = (m, b.Serial);
				return;
			}
			if (e.Vide > 0f) { (e.Vide, e.Parti) = (0f, false); if (e.Fin) { (coup, e.T) = (Final, 0f); b.Life = Math.Max(b.Life, (int)(k.Life * 0.02f)); PatronScene.Dire("reprise"); } else if (coup is not (Arrive or Final or Agonie)) { coup = Pause; e.T = 3f; } }
			// Il s'occupe d'une personne à la fois, et change à chaque attaque.
			if (la.Count > 0) { var c = la.FirstOrDefault(p => p.Id == e.Vise, la[0]); joueur = c.Pied + Vector3.Up * 1.3f; e.Vise = c.Id; }
			Vector3 moi = b.Position + Vector3.Up * Grand * 0.5f, vers = joueur - moi;
			if ((e.Muet -= dt) <= 0f) { e.Muet = 4f; OuvrirArene(e.Centre); } // pour ceux qui arrivent en cours de route
			e.Reserve = Math.Min(k.Life * 0.05f, e.Reserve + k.Life * 0.014f * Cadence * dt);

			int veut = b.Life < k.Life * 0.33f ? 2 : b.Life < k.Life * 0.66f ? 1 : 0;
			if (veut > phase && coup is not (Arrive or Colere)) (b.Phase, phase, coup, e.T, e.Pas, e.Dite) = (phase + 1, phase + 1, Colere, 0f, 0, -1);
			else if (phase == 2 && !e.Fin && coup is not (Arrive or Colere) && b.Life <= k.Life * 0.03f) { (e.Fin, coup, e.T) = (true, Final, 0f); Viser(b, new Vector3(m.NextFloat() * 900f, m.NextFloat() * MathF.Tau, m.NextFloat() < 0.5f ? -1f : 1f)); }
			b.Shielded = coup is Arrive or Colere or Final; // on ne coupe pas la parole au patron
			Parler(e, phase, coup, la, dt);

			float vite = coup is Arrive or Final or Agonie or Horloge or Mains or SolPiege or Vire or Pause or EnDeux ? 1f : (1f + 0.14f * phase) * (Revanche ? 1.18f : 1f), avant = e.T, t = e.T += dt * vite;
			Vector3 plat = new(-vers.X, 0f, -vers.Z);
			plat = plat.LengthSquared() < 0.01f ? Vector3.UnitX : Vector3.Normalize(plat);
			Vector3 cote = new(-plat.Z, 0f, plat.X), pied = joueur - Vector3.Up * 1.3f;
			bool Bat(float debut, float pas, int fois)
			{
				int n = (int)MathF.Floor((t - debut) / pas);
				return n >= 0 && n < fois && (int)MathF.Floor((avant - debut) / pas) < n;
			}
			bool Passe(float q) => avant < q && t >= q;
			float force = (1f + 0.35f * k.Difficulty) * Renfort.Force(Renfort.Joueurs) * (Revanche ? 1.3f : 1f);
			void Tirer(int quoi, Vector3 d, Vector3 v)
			{
				int degats = (int)((quoi == 2 ? 62 : quoi == 3 ? 84 : 50) * force);
				if (m.Shots != null && m.Shots.TryHostileKind(Tir(quoi), out int s) && ++Envoyes > 0) m.Shots.SpawnHostile(s, d, v, degats, Patron.Id);
			}
			void Anneau(Vector3 d, int nb, float v, float haut, float tour = 0f)
			{
				for (int n = 0; n < nb; n++)
				{
					float a = (n + tour) * MathF.Tau / nb;
					var r = new Vector3(MathF.Cos(a), haut, MathF.Sin(a));
					Tirer(n & 1, d + r * 1.5f, Vector3.Normalize(r) * v);
				}
			}
			Vector3 Main_(float s) => b.Position + Vector3.Up * 5.2f - plat * 2.6f + cote * 4.4f * s;
			Vector3 AuSol(Vector3 p) => new(p.X, e.Centre.Y, p.Z);

			float duree;
			switch (coup)
			{
				case Arrive: // il tombe du ciel et se pose au milieu du logo
				{
					float q = Math.Clamp((t - 3.4f) / 1.9f, 0f, 1f);
					b.Position = e.Centre + Vector3.Up * (80f * (1f - q * q) + 0.2f);
					(b.Velocity, b.Heading) = (Vector3.Zero, 0f);
					duree = DureeArrivee;
					break;
				}
				case Colere: // il se redresse, tout explose autour de lui
					Planer(b, e.Centre + Vector3.Up * 6f, dt, 24f);
					if (Passe(1.5f)) foreach (float h in new[] { -0.45f, 0f, 0.5f }) Anneau(moi, 20, 13f, h, h);
					duree = 4.6f;
					break;
				case Pixels: // des deux mains, l'une après l'autre
					Planer(b, pied + plat * 15f + cote * MathF.Sin(b.Age * 1.3f) * 7f + Vector3.Up * 1.5f, dt, 22f);
					if (Bat(0.7f, 0.13f, 18))
					{
						int n = (int)((t - 0.7f) / 0.13f);
						float s = n % 2 == 0 ? 1f : -1f, a = MathF.Sin(n * 0.55f) * 0.34f;
						Vector3 main = Main_(s), d = Vector3.Normalize(joueur - main);
						Tirer(n & 1, main + d, Vector3.Transform(d, Matrix.CreateRotationY(a)) * 20f);
						if (phase > 0 || n % 3 == 0) Tirer(n & 1, main + d, Vector3.Transform(d, Matrix.CreateRotationY(-a * 1.7f)) * 17f);
					}
					duree = 3.7f;
					break;
				case Poing: // il recule le bras, ses yeux s'allument, puis il fonce tout droit
					if (t < 0.95f)
					{
						Planer(b, pied + plat * 15f + Vector3.Up * 0.3f, dt * 1.4f, 26f);
						if (t < 0.72f) e.Regard = Vector3.Normalize(vers + Vector3.Down * 0.5f); // il ne vise plus juste avant de partir
						Viser(b, moi + e.Regard * 30f);
					}
					else if (t < 1.65f) { b.State = MobState.Charging; Aller(b, e.Regard * 42f, 1f, dt); }
					else Aller(b, b.Velocity * 0.86f, 1f, dt);
					if (Passe(1.66f)) { Anneau(b.Position + Vector3.Up * 1.4f, 14 + 4 * phase, 14f, 0f); PatronPieges.Onde(AuSol(b.Position)); }
					duree = 2.3f;
					break;
				case Dossiers: // une pluie de dossiers sur chacun
					Planer(b, e.Centre + plat * 13f + Vector3.Up * 8f, dt, 20f);
					if (Bat(0.8f, 0.12f, 20 + 5 * phase))
					{
						int n = (int)((t - 0.8f) / 0.12f);
						foreach (var (_, p) in la)
						{
							float a = n * 2.4f, r = n % 5 == 0 ? 0f : 2f + (n * 37 % 60) / 10f;
							Tirer(2, p + new Vector3(MathF.Cos(a) * r, 18f, MathF.Sin(a) * r), Vector3.Down * (15f + phase * 2f));
						}
					}
					duree = 4.2f + 0.5f * phase;
					break;
				case Chapeau: // il lance son chapeau, qui explose là où il arrive, puis lui revient
				{
					Planer(b, pied + plat * 17f + Vector3.Up * 2f, dt, 20f);
					float u = t % 2.7f, avantU = avant % 2.7f;
					if (avantU < 0.75f && u >= 0.75f)
					{
						Vector3 tete = b.Position + Vector3.Up * 10.5f;
						e.Lance = joueur;
						Viser(b, e.Lance);
						Tirer(3, tete, (e.Lance - tete) / 0.9f);
					}
					if (avantU < 1.65f && u >= 1.65f) foreach (float h in new[] { -0.5f, 0f, 0.55f }) Anneau(e.Lance, 12 + 2 * phase, 12f, h, h * 2f);
					duree = phase == 2 ? 5.3f : 2.7f;
					break;
				}
				case OpenSpace: // des murs de pixels qui tournent autour de lui : il faut sauter ou voler par-dessus
				{
					Planer(b, e.Centre + Vector3.Up * 0.4f, dt, 24f);
					int bras = 4 + (phase == 2 ? 1 : 0);
					if (Bat(1f, 0.11f, 36))
						for (int n = 0; n < bras; n++)
						{
							float a = n * MathF.Tau / bras + t * 0.72f;
							var d = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
							Tirer(n & 1, e.Centre + d * 3f + Vector3.Up * (0.9f + ((int)(t / 0.11f) % 2) * 1.1f), d * 15f);
						}
					duree = 5.4f;
					break;
				}
				case Stagiaires:
					Planer(b, e.Centre + plat * 15f + Vector3.Up * 4f, dt, 18f);
					if (Bat(0.7f, 0.35f, Math.Min(6, 2 + Renfort.Joueurs + phase)) && m.TryKind(Stagiaire.Id, out int st) && Compter(m, Stagiaire.Id) < 9)
						m.Spawn(st, Main_(t % 0.7f < 0.35f ? 1f : -1f));
					duree = 2.8f;
					break;
				case Deadline: // une sphère se referme sur chacun : il faut sortir à temps
					Planer(b, e.Centre + plat * 16f + Vector3.Up * 6f, dt, 20f);
					if (Bat(0.7f, 1.05f, 3))
						foreach (var (_, p) in la)
							for (int n = 0; n < 18; n++)
							{
								float y = 1f - n / 17f * 1.15f, r = MathF.Sqrt(MathF.Max(0f, 1f - y * y)), a = n * 2.39996f;
								var d = new Vector3(MathF.Cos(a) * r, y, MathF.Sin(a) * r);
								Tirer(n & 1, p + Vector3.Up * 1.3f + d * 13f, -d * 10.5f);
							}
					duree = 4.2f;
					break;
				case Mains: // deux mains géantes frappent le toit, l'une après l'autre
				{
					Planer(b, e.Centre + Vector3.Normalize(new Vector3(plat.X, 0f, plat.Z)) * 21f + Vector3.Up * 7f, dt, 20f);
					var (pas, nb) = PatronPieges.Rythme(phase);
					int n = (int)MathF.Floor((t - 0.5f) / pas);
					float u = t - 0.5f - n * pas;
					if (n >= 0 && n < nb && la.Count > 0)
					{
						if (e.Frappe != n) { e.Frappe = n; e.Vise = la[(int)(m.NextFloat() * la.Count) % la.Count].Id; }
						if (u < pas * 0.5f) Viser(b, AuSol(joueur)); // ensuite la main ne bouge plus : il faut partir
					}
					duree = 0.5f + pas * nb + 1.4f;
					break;
				}
				case Horloge: // le toit devient un cadran : sauter la trotteuse, fuir la grande aiguille
					Planer(b, e.Centre + Vector3.Up * 9f, dt, 24f);
					if (avant <= 0.0001f || Passe(0.01f)) Viser(b, new Vector3(m.NextFloat() * MathF.Tau, m.NextFloat() < 0.5f ? -1f : 1f, 0f));
					if (phase == 2 && Bat(3f, 1.6f, 4)) Anneau(moi, 12, 11f, -0.25f, t);
					duree = PatronPieges.DureeHorloge + 0.6f;
					break;
				case SolPiege: // des morceaux de toit s'allument, puis explosent
					Planer(b, e.Centre + Vector3.Up * 10f, dt, 24f);
					if (Passe(0.01f)) Viser(b, new Vector3(m.NextFloat() * 900f, 0f, 0f));
					duree = PatronPieges.DureeSol(phase) + 0.5f;
					break;
				case Vire: // un joueur est viré : des cercles explosent partout où il passe, il doit s'éloigner des autres
					Planer(b, e.Centre + plat * 18f + Vector3.Up * 5f, dt, 18f);
					if (Passe(0.02f))
					{
						e.Vires.Clear();
						var reste = la.ToList();
						for (int n = phase == 2 && la.Count > 3 ? 2 : 1; n > 0 && reste.Count > 0; n--) { var c = reste[(int)(m.NextFloat() * reste.Count) % reste.Count]; reste.Remove(c); e.Vires.Add(c.Id); }
						PatronScene.Virer(e.Vires);
						PatronScene.Dire("vire", string.Join(" et ", e.Vires.Select(Nom)));
					}
					if (Bat(1.3f, 0.42f, 12))
						foreach (int id in e.Vires)
							if (PiedDe(la, id) is { } p) PatronPieges.Cercle(AuSol(p), 1.05f, 3.6f);
					if (Passe(6.5f)) foreach (int id in e.Vires) if (PiedDe(la, id) is { } p) PatronPieges.Cercle(AuSol(p), 1.5f, 9f);
					if (Bat(2f, 0.8f, 6)) { Vector3 main = Main_(t % 1.6f < 0.8f ? 1f : -1f); Tirer(1, main, Vector3.Normalize(joueur - main) * 18f); }
					duree = 8.2f;
					break;
				case Pause: // il boit son café : c'est le moment de taper
					Planer(b, e.Centre + plat * 6f + Vector3.Up * 0.2f, dt, 20f);
					duree = Revanche ? 1.6f : 4.4f;
					break;
				case Final: // la clôture des comptes : trente secondes à tenir
				{
					Planer(b, e.Centre + Vector3.Up * 13f, dt, 24f);
					if (Bat(2.2f, t < 14f ? 1.15f : 0.8f, 60) && t < 30f)
						foreach (var (_, p) in la) PatronPieges.Cercle(AuSol(p), 1.15f, 3.2f);
					if (t is > 13f and < 20f && Bat(13f, 0.5f, 14)) { float x = e.Centre.X + (m.NextFloat() - 0.5f) * 56f; Tirer(2, new Vector3(x, e.Centre.Y + 16f, e.Centre.Z), new Vector3(0f, -14f, 0f)); } // à plat : une pluie de dossiers
					if (t > 21f && Bat(21.5f, 1.7f, 5)) Anneau(moi, 14, 11f, -0.55f, t);
					if (Passe(DureeFinal - 0.1f)) { b.Life = Math.Max(1, (int)(k.Life * 0.012f)); PatronScene.Dire("agonie"); }
					duree = DureeFinal;
					break;
				}
				case EnDeux: // il aplatit tout : chacun se bat sur une seule ligne, comme dans le vrai Terraria (voir Deux)
				{
					Vector3 c = e.Centre;
					float cadence = phase == 2 ? 1.25f : 1f, a = t * cadence, demi = phase == 2 ? 0.8f : 1f;
					bool Coup2(float debut, float pas, int fois) { int n = (int)MathF.Floor((a - debut) / pas); return n >= 0 && n < fois && (int)MathF.Floor((a - dt * cadence - debut) / pas) < n; }
					if (t < 0.05f) Viser(b, new Vector3(joueur.X > c.X ? -1f : 1f, 0f, 0f)); // il se met de l'autre côté
					float cote2 = ((Vector3)Cible.GetValue(b)).X is var s2 && s2 < 0f ? -1f : 1f;
					if (a < 5.6f) // des murs de pixels traversent l'écran : il faut passer par le trou
					{
						Planer(b, c + new Vector3(cote2 * 25f, 1f + 2f * MathF.Sin(a * 2f), 0f), dt * 1.6f, 34f);
						if (Coup2(1.9f, 1.25f * demi, phase == 0 ? 3 : 4))
						{
							e.Trou = (int)(m.NextFloat() * 3f);
							float bas = e.Trou * 2.4f;
							for (float y = 0.6f; y < 15f; y += 1.05f) if (y < bas || y > bas + 4.3f) Tirer((int)y & 1, new Vector3(c.X + cote2 * 27f, c.Y + y, c.Z), new Vector3(-cote2 * 15.5f, 0f, 0f));
						}
					}
					else if (a < 9.6f) // il survole l'écran et laisse tomber ses dossiers
					{
						float u = (a - 5.6f) / 4f, x = MathHelper.Lerp(cote2 * 26f, -cote2 * 26f, u);
						Planer(b, c + new Vector3(x, 12.5f, 0f), dt * 3f, 60f);
						if (Coup2(6f, 0.15f, 23) && (int)((a - 6f) / 0.15f) % 6 < 4) Tirer(2, new Vector3(b.Position.X, c.Y + 11.5f, c.Z), new Vector3(0f, -15f, 0f));
					}
					else // des paquets de pixels roulent au sol, à sauter
					{
						Planer(b, c + new Vector3(-cote2 * 25f, 0.5f, 0f), dt * 1.6f, 34f);
						if (Coup2(10.4f, 0.95f * demi, phase == 2 ? 4 : 3))
							for (int q = 0; q < 6; q++) Tirer(1, new Vector3(c.X - cote2 * (23f - q % 2 * 1.1f), c.Y + 0.6f + q / 2 * 1.05f, c.Z), new Vector3(cote2 * 19f, 0f, 0f));
					}
					b.Position = new Vector3(b.Position.X, b.Position.Y, MathHelper.Lerp(b.Position.Z, c.Z, MathF.Min(1f, dt * 8f)));
					duree = DureeDeux / cadence + 0.6f;
					if (t >= duree - 0.5f && avant < duree - 0.5f) PatronScene.Dire("relief" + (e.Plats + 2) % 3);
					break;
				}
				case Agonie: // à terre, sans défense : il ne manque que le dernier coup
					Planer(b, e.Centre, dt, 16f);
					duree = 9999f;
					break;
				default: // Bug : il disparaît et réapparaît de l'autre côté
					if (Bat(0.55f, 0.85f, 3))
					{
						Anneau(moi, 12, 15f, 0f);
						float a = b.Age * 5.1f;
						(b.Position, b.Velocity) = (pied + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * 14f + Vector3.Up * 2f, Vector3.Zero);
						Garder(b, e.Centre);
						Anneau(b.Position + Vector3.Up * 5f, 12, 15f, 0f, 0.5f);
					}
					else Aller(b, Vector3.Zero, dt * 6f, dt);
					duree = 2.9f;
					break;
			}
			if (coup == EnDeux) b.Heading = vers.X > 0f ? MathF.PI / 2f : -MathF.PI / 2f;
			else if (coup is not (Arrive or Agonie)) b.Heading = MathF.Atan2(vers.X, -vers.Z);
			if (coup != Arrive) Garder(b, e.Centre);
			if (e.T >= duree)
			{
				int[] p = Programme[phase];
				coup = coup == Final ? Agonie : p[e.Pas++ % p.Length];
				(e.T, e.Frappe) = (0f, -1);
				if (la.Count > 1) e.Vise = la[(int)(m.NextFloat() * la.Count) % la.Count].Id;
			}
			Etape.SetValue(b, coup);
			Temps.SetValue(b, e.T);
		}

		private static void Viser(Mob b, Vector3 v) => Cible.SetValue(b, v);

		// Il ne sort jamais de son arène.
		private static void Garder(Mob b, Vector3 c)
		{
			Vector3 loin = b.Position - c; loin.Y = 0f;
			if (loin.Length() > Rayon - 4f) { Vector3 n = Vector3.Normalize(loin) * (Rayon - 4f); b.Position = new Vector3(c.X + n.X, b.Position.Y, c.Z + n.Z); }
			if (b.Position.Y < c.Y) b.Position = new Vector3(b.Position.X, c.Y, b.Position.Z);
		}

		// ---- Ce qu'il raconte ----

		private static void Parler(Combat e, int phase, int coup, List<(int Id, Vector3 Pied)> la, float dt)
		{
			if (e.Mot < 0 && coup == Arrive && e.T > 6.1f) { e.Mot = 0; PatronScene.Dire(Revanche ? "rev0" : "arrivee"); }
			if (e.Mot < phase && coup == Colere && e.T > 0.5f) { e.Mot = phase; PatronScene.Dire("phase" + phase); }
			if (coup == Pause && e.T is > 0f and < 0.2f && e.Dite != e.Pas) { e.Dite = e.Pas; if (!Revanche) PatronScene.Dire(phase == 2 ? "pause1" : "pause0"); else if (e.Pauses++ == 0) PatronScene.Dire("rev1"); e.Parole = 9f; }
			if (coup == EnDeux && e.T is > 0f and < 0.2f && e.Dite != e.Pas) { e.Dite = e.Pas; PatronScene.Dire("plat" + e.Plats++ % 3); e.Parole = 14f; }
			if (coup == Final && e.Mot < 50) { e.Mot = 50; PatronScene.Dire("final"); }
			if (coup is Arrive or Colere or Final or Agonie or EnDeux or Vire || (e.Parole -= dt) > 0f || la.Count == 0) return;
			e.Parole = 13f + Main.rand.NextFloat(5f);
			int n = Main.rand.Next(5);
			if (n == e.Pique) n = (n + 1) % 5;
			e.Pique = n;
			PatronScene.Dire("pique" + (phase * 5 + n), Nom(la[Main.rand.Next(la.Count)].Id));
		}

		// On compte qui tombe, pour le rapport de fin.
		private static void Compter(Combat e)
		{
			foreach (var (id, _, debout) in Presents())
				if (debout) e.Couches.Remove(id);
				else if (e.Couches.Add(id))
				{
					e.Morts.TryGetValue(id, out int n);
					e.Morts[id] = n + 1;
					if (e.T > 0f) PatronScene.Dire("mort" + e.MotMort++ % 4, Nom(id));
				}
		}

		internal static string Rapport()
		{
			Combat e = _dernier;
			if (e == null) return "";
			long total = Math.Max(1, e.Degats.Values.Sum());
			int s = (int)Math.Max(0, Maintenant - e.Debut);
			var l = new List<string> { $"Durée de la réunion : {s / 60} min {s % 60:00} s" };
			foreach (var (q, n) in e.Degats.OrderByDescending(x => x.Value).Take(3).Select((q, n) => (q, n))) l.Add((n == 0 ? "Employé du mois : " : n == 1 ? "Adjoint : " : "Espoir de l'année : ") + $"{Nom(q.Key)} ({100 * q.Value / total} % des dégâts)");
			if (e.Morts.Count > 0) { var q = e.Morts.OrderByDescending(x => x.Value).First(); l.Add($"Le plus viré : {Nom(q.Key)} ({q.Value} fois)"); }
			else l.Add("Aucun licenciement. Le syndicat vous félicite.");
			return string.Join("\n", l);
		}

		private static int Compter(Mobs m, int id) { int n = 0; for (int i = 0; i < m.Count; i++) if (!m[i].Dead && m.KindOf(m[i]).Id == id) n++; return n; }

		// Un stagiaire tourne autour de sa cible, puis fonce.
		private static void Petit(Mobs m, Mob b, in MobKind k, float dt)
		{
			Vector3 joueur = (Vector3)_centre.GetValue(m), moi = b.Position + Vector3.Up * 1f, vers = joueur - moi;
			if (Rachat.But(b) is { } but) { joueur = but; vers = joueur - moi; }
			(b.OnGround, b.Angry, b.State) = (false, true, MobState.Moving);
			if (b.Age > 40f && !Ascenseurs.EstA(b) && !Rachat.EnCours || !(bool)_vivant.GetValue(m) && !Ascenseurs.EstA(b)) { Aller(b, Vector3.Up * 20f, dt * 2f, dt); return; }
			float cycle = (b.Age + b.Serial * 0.37f) % 3.2f;
			if (cycle < 2.2f)
			{
				float a = b.Age * 1.5f + b.Serial * 2.4f;
				Planer(b, joueur + new Vector3(MathF.Cos(a) * 6.5f, 1.6f + MathF.Sin(a * 1.7f), MathF.Sin(a) * 6.5f) - Vector3.Up, dt, 15f);
			}
			else if (cycle < 2.45f) Aller(b, Vector3.Zero, dt * 8f, dt);
			else Aller(b, vers.LengthSquared() > 0.1f && cycle < 2.6f ? Vector3.Normalize(vers) * 21f : b.Velocity, 1f, dt);
			b.Heading = MathF.Atan2(vers.X, -vers.Z);
		}

		// Le chef de service : il tourne lentement, charge d'un bout à l'autre de la salle, et crache des pixels tout autour de lui.
		private static void Chef(Mobs m, Mob b, in MobKind k, float dt)
		{
			Vector3 joueur = (Vector3)_centre.GetValue(m), moi = b.Position + Vector3.Up * 2f, vers = joueur - moi;
			(b.OnGround, b.Angry, b.State) = (false, true, MobState.Moving);
			if (vers.Length() > 45f && !Rachat.EstA(b)) { Aller(b, Vector3.Zero, dt * 4f, dt); return; } // personne dans la salle
			float cycle = b.Age % 5.2f, avant = (b.Age - dt) % 5.2f;
			bool tour = Ascenseurs.EstA(b);
			float fond = tour ? Siege.Etage(4).Y : Rachat.EnCours ? Etat.Sol + 1f : joueur.Y - 1.3f;
			if (cycle < 2.6f)
			{
				float a = b.Age * 0.8f;
				Planer(b, new Vector3(joueur.X + MathF.Cos(a) * 9f, fond + 0.5f, joueur.Z + MathF.Sin(a) * 9f), dt, 11f);
				foreach (float q in new[] { 0.8f, 1.5f, 2.2f })
					if (avant < q && cycle >= q && m.Shots != null)
						for (int n = 0; n < 12; n++)
						{
							float z = (n + q) * MathF.Tau / 12f;
							var r = new Vector3(MathF.Cos(z), 0f, MathF.Sin(z));
							if (m.Shots.TryHostileKind(Tir(n & 1), out int s)) m.Shots.SpawnHostile(s, new Vector3(b.Position.X, joueur.Y, b.Position.Z) + r * 2f, r * 11f, 55, ChefDeService.Id);
						}
			}
			else if (cycle < 3.4f) { Aller(b, Vector3.Zero, dt * 8f, dt); if (cycle < 3.1f) b.Velocity = Vector3.Zero; }
			else if (cycle < 4.5f) { b.State = MobState.Charging; var v = new Vector3(vers.X, 0f, vers.Z); Aller(b, cycle < 3.5f && v.LengthSquared() > 1f ? Vector3.Normalize(v) * 27f : b.Velocity, 1f, dt); }
			else Aller(b, b.Velocity * 0.9f, 1f, dt);
			if (tour) // il ne sort pas de la salle
			{
				Vector3 c = Siege.Etage(4), d = b.Position - c; d.Y = 0f;
				if (d.Length() > 17f) { d = Vector3.Normalize(d) * 17f; b.Position = new Vector3(c.X + d.X, b.Position.Y, c.Z + d.Z); }
				b.Position = new Vector3(b.Position.X, Math.Clamp(b.Position.Y, fond, fond + 2.2f), b.Position.Z);
			}
			if (cycle < 3.4f || cycle > 4.5f) b.Heading = MathF.Atan2(vers.X, -vers.Z);
		}

		private static void Planer(Mob b, Vector3 la, float dt, float max)
		{
			Vector3 v = (la - b.Position) * 2.4f;
			if (v.Length() > max) v = Vector3.Normalize(v) * max;
			Aller(b, v, MathF.Min(1f, dt * 4f), dt);
		}

		private static void Aller(Mob b, Vector3 v, float part, float dt)
		{
			b.Velocity = Vector3.Lerp(b.Velocity, v, MathF.Min(1f, part));
			b.Position += b.Velocity * dt;
			b.Moved += b.Velocity.Length() * dt;
		}

		// ---- L'arène et la victoire ----

		private static void OuvrirArene(Vector3 c)
		{
			(Arene, AreneVue) = (c, Main.GameUpdateCount + 1);
			PatronScene.Envoyer(0, p => { PatronScene.Ecrire(p, c); p.Write(Revanche); });
		}

		// Appelé chez celui qui héberge, à la mort du boss.
		public static void Vaincu()
		{
			if (Main.netMode == NetmodeID.MultiplayerClient) return;
			bool premier = !Etat.PatronBattu;
			Etat.PatronBattu = true;
			if (premier) Factions.Dire(-1, "Foueville appartient à ses habitants ! Le chapeau du Grand Patron trône maintenant sur la fontaine.", Jeu.Or, true);
			string rapport = Rapport();
			if (Main.netMode == NetmodeID.SinglePlayer) { PatronScene.Mort(rapport); Recompense(); return; }
			PatronScene.Envoyer(1, p => { PatronScene.Ecrire(p, Arene); p.Write(rapport); });
			Etat.Partager();
		}

		public static void Recevoir(BinaryReader r) => PatronScene.Recevoir(r);

		public static void Gagner(Vector3 c, string rapport)
		{
			(Arene, AreneVue) = (c, Main.GameUpdateCount + 1);
			if (!Jeu.Pret || Vector3.Distance(Jeu.Pos, c) > 140f) return;
			PatronScene.Mort(rapport);
			Recompense();
		}

		// Chacun reçoit sa part, sans avoir à se battre pour la ramasser.
		private static void Recompense()
		{
			Player j = Main.LocalPlayer;
			bool A(int t) => j.inventory.Concat(j.bank.item).Concat(j.armor).Any(i => i.type == t);
			void Donner(int type, int nb = 1)
			{
				var o = new Item(type, nb);
				o = j.GetItem(Main.myPlayer, o, GetItemSettings.NPCEntityToPlayerInventorySettings);
				if (o == null || o.IsAir) return;
				int vide = Array.FindIndex(j.bank.item, i => i.IsAir);
				if (vide >= 0) { j.bank.item[vide] = o; Jeu.Dire($"Sac plein : {o.Name} est dans ta tirelire.", Jeu.Or); }
				else Jeu.Dire($"Plus de place pour : {o.Name}.", Jeu.Rouge);
			}
			int[] armes = { ModContent.ItemType<CanneDuPatron>(), ModContent.ItemType<Agrafeuse>(), ModContent.ItemType<Tampon>() };
			int[] neuves = armes.Where(t => !A(t)).ToArray();
			Donner(Main.rand.Next(neuves.Length > 0 ? neuves : armes)); // d'abord celles qu'il n'a pas encore
			if (!A(ModContent.ItemType<BadgeMiniCorp>()) ? Main.rand.NextBool(2) : Main.rand.NextBool(6)) Donner(ModContent.ItemType<BadgeMiniCorp>());
			if (!A(ModContent.ItemType<ChapeauDePaille>()) && Main.rand.NextBool(3)) Donner(ModContent.ItemType<ChapeauDePaille>());
			MiniCoin.Donner(Revanche ? 50 : 30, "Indemnités de départ du Grand Patron");
			if (Revanche && !A(ModContent.ItemType<PartsSociales>())) Donner(ModContent.ItemType<PartsSociales>());
			Donner(ItemID.PlatinumCoin, 8);
			Donner(ItemID.LunarBar, Main.rand.Next(8, 15));
			Donner(ItemID.SuperHealingPotion, 8);
			SoundEngine.PlaySound(SoundID.AchievementComplete);
		}

		internal static Mob Modele; // pour le banc
		public static Mob LePatron()
		{
			if (Modele != null) return Modele;
			if (!Jeu.Pret || Jeu.G.Mobs == null) return null;
			Mobs m = Jeu.G.Mobs;
			for (int i = 0; i < m.Count; i++) if (!m[i].Dead && m.KindOf(m[i]).Id == Patron.Id) return m[i];
			return null;
		}

		// On n'abandonne pas une réunion : la barrière repousse ceux qui sont entrés.
		private static bool _dedans;
		private static uint _puni;
		public override void PostUpdateEverything()
		{
			if (_aRetirer.M != null) { _aRetirer.M.Remove(_aRetirer.Serie); _aRetirer = default; }
			if (Main.dedServ || !Jeu.Pret || Patron.Id < 0) return;
			Mob b = AreneVue == 0 ? null : LePatron();
			if (b == null || Main.LocalPlayer.dead) { _dedans = false; return; }
			PlayerController p = Jeu.G.Player;
			Vector3 d = p.Position - Arene;
			float h = d.Y; d.Y = 0f;
			float r = d.Length();
			if (r < Rayon - 1f && h > -3f) { _dedans = true; return; }
			if (!_dedans || r > Rayon + 30f || h < -25f) { _dedans = false; return; }
			Vector3 n = d / r;
			float dehors = Vector3.Dot(p.Velocity, n);
			if (dehors > -9f) p.Velocity -= n * (dehors + 9f);
			if (_puni != 0 && Main.GameUpdateCount - _puni < 45) return;
			_puni = Main.GameUpdateCount;
			PatronPieges.Toucher(45, "a quitté la réunion trop tôt");
			Ecran.Annoncer("La réunion n'est pas terminée !");
		}
	}
}
