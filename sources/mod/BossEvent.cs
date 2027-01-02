using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using TerraVoxel.Physics;

namespace Foueville
{
	// Tant qu'un event n'est pas ouvert, aucun boss n'apparaît : ni avec un objet, ni tout seul.
	public class BossEvent : ModSystem
	{
		private delegate bool OrigRencontre(Mobs m, int sorte, Vector3 la, int second, Vector3 a);
		private delegate Mob OrigSpawn(Mobs m, int sorte, Vector3 pieds);

		internal static readonly HashSet<int> Boss = new() { 4, 13, 35, 50, 113, 125, 126, 127, 134, 222, 245, 262, 266, 370, 398, 439, 636, 657, 668 };
		private static readonly bool[] _vus = new bool[20];
		private static bool _pret;
		private static uint _dernier;

		public static bool Ferme => Etat.BossVerrouilles && !Etat.EventOuvert;

		public override void Load()
		{
			Protection.Brancher(typeof(Mobs), "SpawnEncounter", Rencontre, typeof(int), typeof(Vector3), typeof(int), typeof(Vector3));
			Protection.Brancher(typeof(Mobs), "Spawn", Spawn, typeof(int), typeof(Vector3));
			// 3D Terraria oublie de noter la défaite du Cerfclope et de l'Impératrice.
			Protection.Brancher(typeof(TerraVoxel.Core.VoxelGame), "MarkDefeat", (Func<Func<int, bool>, int, bool>)((orig, id) =>
			{
				PatronApparition.Prevoir(id, !Sceaux.Battu(id));
				if (id == NPCID.HallowBoss) NPC.downedEmpressOfLight = true;
				else if (id == NPCID.Deerclops) NPC.downedDeerclops = true;
				else if (id == Patron.Id) CombatDuPatron.Vaincu();
				else return orig(id);
				return true;
			}), typeof(int));
		}

		// Un boss déjà battu pendant un event est libre : chacun peut le rappeler quand il veut.
		private static bool Bloque(Mobs m, int sorte)
		{
			if (!Ferme || sorte < 0) return false;
			int id = m.KindAt(sorte).Id;
			return Boss.Contains(id) && !Sceaux.Battu(id);
		}

		private static bool Rencontre(OrigRencontre orig, Mobs m, int sorte, Vector3 la, int second, Vector3 a)
		{
			if (!Bloque(m, sorte))
			{
				if (sorte >= 0 && Boss.Contains(m.KindAt(sorte).Id)) Renfort.Preparer(m, la);
				return orig(m, sorte, la, second, a);
			}
			Prevenir();
			return false;
		}

		private static Mob Spawn(OrigSpawn orig, Mobs m, int sorte, Vector3 pieds) => Bloque(m, sorte) ? null : orig(Seul(m, sorte, pieds), sorte, pieds);

		// Un boss venu tout seul (Reine des abeilles d'une larve, Roi Slime d'une pluie...) se renforce aussi.
		private static Mobs Seul(Mobs m, int sorte, Vector3 pieds)
		{
			if (sorte >= 0 && m.BossAbout == 0 && m.KindAt(sorte).Id is int id && id != 126 && Boss.Contains(id)) Renfort.Preparer(m, pieds);
			return m;
		}

		public static void Prevenir()
		{
			if (Main.dedServ || _dernier != 0 && Main.GameUpdateCount - _dernier < 180)
				return;
			_dernier = Main.GameUpdateCount;
			Jeu.Dire("Ce boss n'a pas encore été battu : il n'apparaît que pendant les events.", Jeu.Or);
		}

		public override void ClearWorld() => _pret = false;

		private static readonly (string nom, Func<bool> battu)[] Liste =
		{
			("Roi Slime", () => NPC.downedSlimeKing), ("Œil de Cthulhu", () => NPC.downedBoss1), ("Boss du mal", () => NPC.downedBoss2),
			("Reine des abeilles", () => NPC.downedQueenBee), ("Squeletron", () => NPC.downedBoss3), ("Cerfclope", () => NPC.downedDeerclops)
		};

		public override void PostUpdateEverything()
		{
			if (!Main.dedServ && !Jeu.Pret || !Etat.Fonde || Main.netMode == NetmodeID.MultiplayerClient)
				return;
			for (int i = 0; i < Liste.Length; i++)
			{
				bool b = Liste[i].battu();
				// Au premier passage on rattrape aussi les boss déjà battus.
				if (b && (!_vus[i] || !_pret) && !Etat.Batis.Contains(Liste[i].nom))
					Village.Victoire(Liste[i].nom);
				_vus[i] = b;
			}
			_pret = true;
		}
	}

	public class ObjetsDeBoss : GlobalItem
	{
		public override bool CanUseItem(Item item, Player player)
		{
			if (BossEvent.Ferme && !Sceaux.Battu(Appelle(item.type)) && item.type < ItemID.Count && ItemID.Sets.SortingPriorityBossSpawns[item.type] >= 0 && item.type != ItemID.LifeCrystal && item.type != ItemID.ManaCrystal && item.consumable | item.useStyle == ItemUseStyleID.HoldUp && EstAppel(item.type))
			{
				if (player.whoAmI == Main.myPlayer)
					BossEvent.Prevenir();
				return false;
			}
			return true;
		}

		private static int Appelle(int t) => t switch
		{
			ItemID.SlimeCrown => 50, ItemID.SuspiciousLookingEye => 4, ItemID.WormFood => 13, ItemID.BloodySpine => 266, ItemID.Abeemination => 222, ItemID.DeerThing => 668, ItemID.QueenSlimeCrystal => 657,
			ItemID.MechanicalEye => 125, ItemID.MechanicalWorm => 134, ItemID.MechanicalSkull => 127, ItemID.CelestialSigil => 398, ItemID.LihzahrdPowerCell => 245, _ => 0
		};
		private static bool EstAppel(int t) => t is ItemID.SlimeCrown or ItemID.SuspiciousLookingEye or ItemID.WormFood or ItemID.BloodySpine or ItemID.Abeemination
			or ItemID.DeerThing or ItemID.QueenSlimeCrystal or ItemID.MechanicalEye or ItemID.MechanicalWorm or ItemID.MechanicalSkull or ItemID.CelestialSigil or ItemID.LihzahrdPowerCell;
	}
}
