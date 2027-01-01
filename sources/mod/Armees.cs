using System;
using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent.Events;
using Terraria.ID;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Physics;

namespace Foueville
{
	// Deux armées que 3D Terraria avait laissées de côté : la Légion de givre et l'Armée des Anciens.
	// Elles passent par son système d'invasion (type 2), donc barre, musique, apparitions et multijoueur suivent.
	public class Armees : ModSystem
	{
		private const int Type = 2;
		private static bool _anciens, _appele, _tue, _givre;
		private static int _rang, _chef;
		public static Mobs Vus;
		public static int Chef => _chef;

		private delegate int OrigChoix(Mobs m, EventState e, int id, bool animal, MobPlace lieu, byte terre, bool nuit, bool eau, bool ciel);
		private delegate MobKind OrigDecrire(int net, NPC npc, out bool repli);
		private delegate bool OrigAppel(VoxelGame g, Item tenu, bool presse);

		private static bool Notre(int objet) => objet is ItemID.SnowGlobe or ItemID.DD2ElderCrystal;
		private static bool Ancien(int id) => id >= NPCID.DD2Betsy && id <= NPCID.DD2LightningBugT3;
		private static int Rang => NPC.downedGolemBoss ? 3 : NPC.downedMechBossAny ? 2 : 1;
		private static bool Gagne(int r) => r == 1 ? DD2Event.DownedInvasionT1 : r == 2 ? DD2Event.DownedInvasionT2 : DD2Event.DownedInvasionT3;

		public override void Load()
		{
			Protection.Brancher(typeof(VoxelGame), "InvasionBuilt", (Func<Func<int, bool>, int, bool>)((orig, t) => t == Type || orig(t)), typeof(int));
			Protection.Brancher(typeof(VoxelGame), "StartSharedEvent", (Func<Func<int, bool>, int, bool>)((orig, t) => Notre(t) ? Demarrer(t) : orig(t)), typeof(int));
			Protection.Brancher(typeof(VoxelGame), "SurfaceEvent", (Func<OrigChoix, Mobs, EventState, int, bool, MobPlace, byte, bool, bool, bool, int>)Choisir, typeof(Mobs), typeof(EventState), typeof(int), typeof(bool), typeof(MobPlace), typeof(byte), typeof(bool), typeof(bool), typeof(bool));
			Protection.Brancher(typeof(VoxelGame), "EventTrack", (Func<Func<VoxelGame, int, int>, VoxelGame, int, int>)((orig, g, sinon) => Main.invasionType == Type && (bool)Ici.GetValue(g) ? _anciens ? MusicID.OldOnesArmy : MusicID.GoblinInvasion : orig(g, sinon)), typeof(int));
			Protection.Brancher(typeof(VoxelGame), "CallEvent", (Func<OrigAppel, VoxelGame, Item, bool, bool>)Appeler, typeof(Item), typeof(bool));
			Protection.Brancher(typeof(MobRoster), "Describe", (Decrit)Decrire, typeof(int), typeof(NPC), typeof(bool).MakeByRefType());
			On_NPC.GetNPCInvasionGroup += Groupe;
			On_Main.UpdateInvasion += Avancer;
			On_Main.InvasionWarning += Annoncer;
			On_Main.ReportInvasionProgress += (orig, fait, total, icone, vague) => orig(fait, total, _anciens && icone == Type + 3 ? 3 : icone, vague);
		}

		public override void ClearWorld() => (_anciens, _appele, _tue, _rang, _chef) = (false, false, false, 0, 0);

		public override void SaveWorldData(Terraria.ModLoader.IO.TagCompound t) { if (_anciens) { t["anciens"] = _rang; t["chefTue"] = _tue; t["chefVenu"] = _appele; } }

		public override void LoadWorldData(Terraria.ModLoader.IO.TagCompound t)
		{
			_anciens = Main.invasionType == Type && t.ContainsKey("anciens");
			if (!_anciens) return;
			(_rang, _tue, _appele, _givre) = (t.GetInt("anciens"), t.GetBool("chefTue"), t.GetBool("chefVenu"), NPC.downedFrost);
			_chef = _rang == 3 ? NPCID.DD2Betsy : _rang == 2 ? NPCID.DD2OgreT2 : NPCID.DD2DarkMageT1;
		}

		public override void AddRecipes()
		{
			// La boule à neige ne tombe que des cadeaux de Noël : on peut aussi la fabriquer.
			Recipe.Create(ItemID.SnowGlobe).AddIngredient(ItemID.Glass, 10).AddIngredient(ItemID.SnowBlock, 50).AddIngredient(ItemID.SoulofLight, 3).AddTile(TileID.MythrilAnvil).Register();
		}

		// ---- Départ ----

		private static readonly System.Reflection.PropertyInfo Ici = typeof(VoxelGame).GetProperty("InvadersHere", Jeu.Tout);
		private static bool _bas;
		private static readonly System.Reflection.MethodInfo Demande = typeof(VoxelGame).GetMethod("RequestOnline", Jeu.Tout), Servi = typeof(VoxelGame).GetMethod("SeeUsed", Jeu.Tout);

		private static bool Appeler(OrigAppel orig, VoxelGame g, Item tenu, bool presse)
		{
			if (tenu == null || tenu.IsAir || !Notre(tenu.type)) return orig(g, tenu, presse);
			bool clic = presse && !_bas;
			_bas = presse;
			if (!clic) return true;
			if (tenu.type == ItemID.DD2ElderCrystal && BossEvent.Ferme && !Gagne(Rang)) { BossEvent.Prevenir(); return true; }
			if (Main.netMode == NetmodeID.MultiplayerClient) { Demande.Invoke(g, new object[] { 0, tenu.type, Jeu.Pos }); return true; }
			if (!Demarrer(tenu.type)) { Jeu.Dire("Une autre invasion est déjà en cours.", Jeu.Rouge); return true; }
			Terraria.Audio.SoundEngine.PlaySound(SoundID.Roar);
			Servi.Invoke(g, new object[] { tenu });
			if (--tenu.stack <= 0) tenu.TurnToAir();
			return true;
		}

		public static bool Demarrer(int objet)
		{
			if (Main.invasionType != 0 || Main.pumpkinMoon || Main.snowMoon) return false;
			bool anciens = objet == ItemID.DD2ElderCrystal;
			if (anciens && Main.netMode != NetmodeID.SinglePlayer && BossEvent.Ferme && !Gagne(Rang)) return false;
			int n = 0;
			foreach (Player p in Main.ActivePlayers) n++;
			n = Math.Max(1, n);
			(_anciens, _appele, _tue, _givre) = (anciens, false, false, NPC.downedFrost);
			_rang = Rang;
			_chef = _rang == 3 ? NPCID.DD2Betsy : _rang == 2 ? NPCID.DD2OgreT2 : NPCID.DD2DarkMageT1;
			Main.invasionType = Type;
			Main.invasionSize = Main.invasionSizeStart = Main.invasionProgressMax = anciens ? 40 + 20 * _rang + 20 * n : 60 + 30 * n;
			Main.invasionProgress = 0;
			Main.invasionProgressIcon = Type + 3;
			Main.invasionProgressWave = 0;
			Main.invasionWarn = 0;
			Main.invasionDelay = 0;
			Main.invasionX = Main.spawnTileX;
			Dire(anciens ? "L'Armée des Anciens attaque le village !" : "La Légion de givre attaque le village !");
			Partager();
			return true;
		}

		// ---- Troupes ----

		private static int Choisir(OrigChoix orig, Mobs m, EventState e, int id, bool animal, MobPlace lieu, byte terre, bool nuit, bool eau, bool ciel)
		{
			if (!e.InvadersHere || Main.invasionType != Type || e.Invasion != Type || Main.invasionSize <= 0) return orig(m, e, id, animal, lieu, terre, nuit, eau, ciel);
			Vus = m;
			if (eau) return 0;
			float h = m.NextFloat();
			if (!_anciens) return h < .4f ? NPCID.MisterStabby : h < .7f ? NPCID.SnowmanGangsta : NPCID.SnowBalla;
			// Le chef arrive quand il ne reste plus qu'un cinquième de l'armée.
			if (!_appele && Main.invasionSize <= Math.Max(8, Main.invasionSizeStart / 5)) { _appele = true; Dire(_rang == 3 ? "Betsy arrive !" : _rang == 2 ? "L'ogre arrive !" : "Le mage noir arrive !"); return _chef; }
			if (_appele && !_tue && (!m.TryKind(_chef, out int k) || m.CountOf(k) == 0) && h < .3f) return _chef;
			int[] t = _rang switch
			{
				1 => new[] { 552, 552, 552, 555, 558, 558, 561, 566 },
				2 => new[] { 553, 553, 556, 559, 562, 568, 570, 572, 574 },
				_ => new[] { 554, 554, 557, 560, 563, 567, 569, 571, 573, 575, 578, 565, 577 }
			};
			int c = t[(int)(m.NextFloat() * t.Length) % t.Length];
			// Pas deux gros à la fois.
			return c is 565 or 577 && (m.NextFloat() < .6f || m.TryKind(c, out int s) && m.CountOf(s) > 0) ? 554 : c;
		}

		// 3D Terraria demande ce groupe à chaque mort : c'est là qu'on sait que le chef est tombé.
		private static int Groupe(On_NPC.orig_GetNPCInvasionGroup orig, int id)
		{
			if (!_anciens || Main.invasionType != Type) return orig(id);
			if (id == _chef && _appele && Main.netMode != NetmodeID.MultiplayerClient) _tue = true;
			return Ancien(id) ? Type : orig(id) == Type ? 0 : orig(id);
		}

		private static void Avancer(On_Main.orig_UpdateInvasion orig)
		{
			if (Main.invasionType == Type && _anciens && Main.netMode != NetmodeID.MultiplayerClient)
			{
				if (_tue && Main.invasionSize < 8) Main.invasionSize = 0;
				if (Main.invasionSize <= 0)
				{
					if (!_tue) Main.invasionSize = 1;
					else { Victoire(); return; }
				}
			}
			orig();
		}

		private static void Victoire()
		{
			(Main.invasionType, Main.invasionSize, Main.invasionDelay) = (0, 0, 0);
			_anciens = false;
			NPC.downedFrost = _givre;
			if (_rang == 1) DD2Event.DownedInvasionT1 = true; else if (_rang == 2) DD2Event.DownedInvasionT2 = true; else DD2Event.DownedInvasionT3 = true;
			Dire("L'Armée des Anciens est vaincue !");
			if (Main.netMode == NetmodeID.Server) NetMessage.SendData(MessageID.WorldData);
			Partager(_rang);
			if (Main.netMode == NetmodeID.SinglePlayer) Recompense(_rang);
		}

		private static void Recompense(int rang)
		{
			int n = rang == 3 ? 100 : rang == 2 ? 45 : 15;
			Main.LocalPlayer.QuickSpawnItem(Main.LocalPlayer.GetSource_Misc("Foueville"), ItemID.DefenderMedal, n);
			Jeu.Dire($"Tu reçois {n} médailles du défenseur, à dépenser chez le tavernier.", Jeu.Vert);
		}

		private static void Annoncer(On_Main.orig_InvasionWarning orig) { if (Main.invasionType != Type || !_anciens) orig(); }

		private static void Dire(string t)
		{
			if (Main.netMode == NetmodeID.Server) Factions.Dire(-1, t, Jeu.Or); else Jeu.Dire(t, Jeu.Or);
		}

		// ---- Réseau ----

		private static void Partager(int gagne = 0)
		{
			if (Main.netMode != NetmodeID.Server) return;
			ModPacket p = Foueville.Moi.GetPacket();
			p.Write((byte)17); p.Write(_anciens); p.Write((byte)gagne); p.Write(Main.invasionSizeStart);
			p.Send();
		}

		public static void Recevoir(BinaryReader r)
		{
			bool a = r.ReadBoolean(); int g = r.ReadByte(), t = r.ReadInt32();
			if (Main.netMode != NetmodeID.MultiplayerClient) return;
			(_anciens, Main.invasionSizeStart) = (a, t);
			if (g is > 0 and < 4) Recompense(g);
		}

		public override void PostUpdateEverything()
		{
			if (Main.invasionType != Type && _anciens && Main.netMode != NetmodeID.MultiplayerClient) { _anciens = false; Partager(); }
			// Ceux qui rejoignent en cours de route apprennent aussi quelle armée est là.
			else if (_anciens && Main.netMode == NetmodeID.Server && Main.GameUpdateCount % 300 == 0) Partager();
		}

		// ---- Combat ----

		private delegate MobKind Decrit(OrigDecrire orig, int net, NPC npc, out bool repli);

		// Betsy, le mage noir, l'ogre et le scarabée de foudre n'avaient ni vol ni attaque à distance.
		private static MobKind Decrire(OrigDecrire orig, int net, NPC npc, out bool repli)
		{
			MobKind k = orig(net, npc, out repli);
			(int modele, int tir, float vitesse, float attente) = net switch
			{
				NPCID.DD2Betsy => (NPCID.RedDevil, ProjectileID.DD2BetsyFireball, 14f, 1.1f),
				NPCID.DD2DarkMageT1 or NPCID.DD2DarkMageT3 => (NPCID.RedDevil, ProjectileID.DD2DarkMageBolt, 9f, 1.6f),
				NPCID.DD2LightningBugT3 => (NPCID.RedDevil, ProjectileID.DD2LightningBugZap, 9f, 2f),
				NPCID.DD2OgreT2 or NPCID.DD2OgreT3 => (0, ProjectileID.DD2OgreSpit, 9f, 3f),
				_ => (0, 0, 0f, 0f)
			};
			if (tir == 0) return k;
			if (modele != 0)
			{
				MobKind d = orig(modele, ContentSamples.NpcsByNetId[modele], out _);
				(k.Family, k.Role, k.Style, k.Speed, k.Acceleration, k.Reach, k.Sight, k.Air, k.R20, k.Group) = (d.Family, d.Role, d.Style, d.Speed, d.Acceleration, d.Reach, Math.Max(d.Sight, 40f), d.Air, d.R20, d.Group);
				k.Flags = d.Flags | k.Flags & MobFlags.Boss;
				repli = false;
			}
			k.Flags |= MobFlags.Shoots;
			(k.ShotId, k.ShotDamage, k.ShotSpeed, k.ShotWait) = (tir, Math.Max(1, (int)(npc.damage * .4f)), vitesse * 3.75f, attente);
			return k;
		}
	}
}
