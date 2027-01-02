using System;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using TerraVoxel.World;

namespace Foueville
{
	// Un sceau par boss. Dès que le boss a été battu (pendant un event), tout le monde peut fabriquer son sceau et le rappeler.
	public class Sceaux : ModSystem
	{
		public record Boss(string Nom, int Id, int Image, Func<bool> Battu, int Atelier, params (int objet, int nb)[] Prix);

		internal static bool SansLune; // copie de test : pas besoin d'avoir fini le jeu pour l'essayer
		public static Boss[] Tous =
		{
			new("Roi Slime", 50, ItemID.KingSlimeTrophy, () => NPC.downedSlimeKing, TileID.WorkBenches, (ItemID.Gel, 40)),
			new("Œil de Cthulhu", 4, ItemID.EyeofCthulhuTrophy, () => NPC.downedBoss1, TileID.WorkBenches, (ItemID.Lens, 6)),
			new("Dévoreur de mondes", 13, ItemID.EaterofWorldsTrophy, () => NPC.downedBoss2, TileID.WorkBenches, (ItemID.RottenChunk, 15)),
			new("Cerveau de Cthulhu", 266, ItemID.BrainofCthulhuTrophy, () => NPC.downedBoss2, TileID.WorkBenches, (ItemID.Vertebrae, 15)),
			new("Reine des abeilles", 222, ItemID.QueenBeeTrophy, () => NPC.downedQueenBee, TileID.WorkBenches, (ItemID.Stinger, 5), (ItemID.BottledHoney, 3)),
			new("Squeletron", 35, ItemID.SkeletronTrophy, () => NPC.downedBoss3, TileID.WorkBenches, (ItemID.Bone, 30)),
			new("Cerfclope", 668, ItemID.DeerclopsTrophy, () => NPC.downedDeerclops, TileID.WorkBenches, (ItemID.FlinxFur, 3), (ItemID.IceBlock, 30)),
			new("Mur de chair", 113, ItemID.WallofFleshTrophy, () => Main.hardMode, TileID.Anvils, (ItemID.Hellstone, 20)),
			new("Reine Slime", 657, ItemID.QueenSlimeTrophy, () => NPC.downedQueenSlime, TileID.Anvils, (ItemID.CrystalShard, 10), (ItemID.Gel, 40)),
			new("Jumeaux", 125, ItemID.RetinazerTrophy, () => NPC.downedMechBoss2, TileID.Anvils, (ItemID.Lens, 6), (ItemID.SoulofLight, 6)),
			new("Destructeur", 134, ItemID.DestroyerTrophy, () => NPC.downedMechBoss1, TileID.Anvils, (ItemID.SoulofNight, 6), (ItemID.IronBar, 5)),
			new("Squeletron Prime", 127, ItemID.SkeletronPrimeTrophy, () => NPC.downedMechBoss3, TileID.Anvils, (ItemID.Bone, 30), (ItemID.SoulofLight, 3), (ItemID.SoulofNight, 3)),
			new("Plantera", 262, ItemID.PlanteraTrophy, () => NPC.downedPlantBoss, TileID.MythrilAnvil, (ItemID.JungleSpores, 10), (ItemID.ChlorophyteOre, 15)),
			new("Golem", 245, ItemID.GolemTrophy, () => NPC.downedGolemBoss, TileID.MythrilAnvil, (ItemID.LunarTabletFragment, 8)),
			new("Duc Carpe", 370, ItemID.DukeFishronTrophy, () => NPC.downedFishron, TileID.MythrilAnvil, (ItemID.GlowingMushroom, 40), (ItemID.Worm, 3)),
			new("Impératrice de la lumière", 636, ItemID.FairyQueenTrophy, () => NPC.downedEmpressOfLight, TileID.MythrilAnvil, (ItemID.PixieDust, 20), (ItemID.SoulofLight, 10)),
			new("Cultiste", 439, ItemID.AncientCultistTrophy, () => NPC.downedAncientCultist, TileID.MythrilAnvil, (ItemID.Ectoplasm, 8)),
			new("Seigneur de la Lune", 398, ItemID.MoonLordTrophy, () => NPC.downedMoonlord, TileID.LunarCraftingStation, (ItemID.FragmentSolar, 3), (ItemID.FragmentVortex, 3), (ItemID.FragmentNebula, 3), (ItemID.FragmentStardust, 3))
		};

		public static bool Battu(int id)
		{
			if (id == 126) id = 125; // les Jumeaux sont deux
			foreach (Boss b in Tous) if (b.Id == id) return b.Battu();
			return false;
		}

		public override void Load()
		{
			// Notre propre boss : son numéro dépend des mods installés, on ne le connaît qu'ici.
			var patron = new Patron(); Mod.AddContent(patron); Patron.Id = patron.Type;
			var petit = new Stagiaire(); Mod.AddContent(petit); Stagiaire.Id = petit.Type;
			var chef = new ChefDeService(); Mod.AddContent(chef); ChefDeService.Id = chef.Type;
			Renfort.Corps.Add(Patron.Id);
			BossEvent.Boss.Add(Patron.Id);
			Tous = Tous.Append(new Boss("Le Grand Patron", Patron.Id, 0, () => Etat.PatronBattu, TileID.LunarCraftingStation, (ItemID.LunarBar, 4), (ItemID.FragmentSolar, 2), (ItemID.FragmentVortex, 2), (ItemID.FragmentNebula, 2), (ItemID.FragmentStardust, 2))).ToArray();
			foreach (Boss b in Tous) Mod.AddContent(new Sceau(b));
		}

		// Le Grand Patron ne se déplace pas tant que le Seigneur de la Lune est là.
		private static string TropTot(Boss b) => b.Id != Patron.Id ? !b.Battu() ? "il faut d'abord le battre pendant un event." : null
			: !NPC.downedMoonlord && !SansLune ? "il ne vient qu'après la défaite du Seigneur de la Lune." : !b.Battu() && BossEvent.Ferme ? "la première fois, il faut un event ouvert." : null;

		// Pourquoi ce boss ne peut pas venir ici, ou null si tout va bien.
		public static string Refus(int id, VoxelWorld w, Vector3 p)
		{
			if (Etat.Contient((int)p.X, (int)p.Z) && id != 113 && id != Patron.Id) return "pas dans le village.";
			if (id == Patron.Id && !NPC.downedMoonlord && !SansLune) return "il ne vient qu'après la défaite du Seigneur de la Lune.";
			if (Main.dayTime && id is 4 or 35 or 125 or 127 or 134 or 636 && Main.dayTime) return "il ne vient que la nuit.";
			if (id == 113 && p.Y > -640f) return "il faut être en enfer.";
			var (terres, ou) = id switch { 13 => (new byte[] { 4, 5 }, "la corruption"), 266 => (new byte[] { 5 }, "le carmin"), 222 or 262 => (new byte[] { 3 }, "la jungle"), _ => (null, "") };
			var chez = Jeu.Methode(typeof(TerraVoxel.Physics.Mobs), "InLand", typeof(VoxelWorld), typeof(Vector3), typeof(byte));
			if (terres != null && !Array.Exists(terres, b => (bool)chez.Invoke(null, new object[] { w, p, b }))) return $"va dans {ou}, sinon il s'enfuit.";
			return null;
		}

		public static void Utiliser(Boss b, Item objet)
		{
			string non = TropTot(b) ?? Refus(b.Id, Jeu.G.World, Jeu.Pos) ?? (Jeu.G.Mobs.BossAbout != 0 ? "un boss est déjà là." : null);
			if (non != null) { Jeu.Dire($"{b.Nom} : {non}", Jeu.Rouge); return; }
			if (Main.netMode == NetmodeID.MultiplayerClient)
			{
				ModPacket m = Foueville.Moi.GetPacket();
				m.Write((byte)14); m.Write(b.Id);
				m.Send();
			}
			else if (Admin.Appeler(Main.myPlayer, b.Id)) Prendre(b.Id);
			else Jeu.Dire($"{b.Nom} ne peut pas apparaître ici.", Jeu.Rouge);
		}

		private static void Prendre(int id)
		{
			Player j = Main.LocalPlayer;
			SoundEngine.PlaySound(SoundID.Roar);
			Item o = j.HeldItem.ModItem is Sceau s && s.Le.Id == id ? j.HeldItem : j.inventory.FirstOrDefault(i => i.ModItem is Sceau t && t.Le.Id == id);
			if (o != null && --o.stack <= 0) o.TurnToAir();
		}

		// Serveur : quelqu'un utilise un sceau. Client : le boss est venu, on perd le sceau.
		public static void Recevoir(BinaryReader r, int de)
		{
			int id = r.ReadInt32();
			if (Main.netMode == NetmodeID.MultiplayerClient) { Prendre(id); return; }
			Boss b = Array.Find(Tous, x => x.Id == id);
			if (b == null || TropTot(b) != null) return;
			if (!Admin.Appeler(de, id)) { Factions.Dire(de, $"{b.Nom} ne peut pas apparaître ici ou maintenant.", Jeu.Rouge); return; }
			ModPacket m = Foueville.Moi.GetPacket();
			m.Write((byte)14); m.Write(id);
			m.Send(de);
			if (id != Patron.Id) Factions.Dire(-1, $"{Main.player[de].name} a appelé {b.Nom} !", Jeu.Or);
		}
	}

	[Autoload(false)]
	public class Sceau : ModItem
	{
		public Sceaux.Boss Le;
		public Sceau(Sceaux.Boss b) => Le = b;
		protected override bool CloneNewInstances => true;
		private bool Contrat => Le.Id == Patron.Id;
		public override string Name => Contrat ? "ContratDuPatron" : "Sceau" + Le.Id;
		public override string Texture => Contrat ? "Foueville/Images/Contrat" : "Terraria/Images/Item_" + Le.Image;
		public override LocalizedText DisplayName => Contrat ? Language.GetOrRegister("Mods.Foueville.Patron.Contrat", () => "Contrat d'embauche") : Language.GetOrRegister("Mods.Foueville.Sceaux.Nom" + Le.Id, () => "Sceau : " + Le.Nom);
		public override LocalizedText Tooltip => Contrat ? Language.GetOrRegister("Mods.Foueville.Patron.ContratAide", () => "Clic : appelle le Grand Patron\nSe fabrique après la défaite du Seigneur de la Lune\n« Lisez bien les petites lignes. »") : Language.GetOrRegister("Mods.Foueville.Sceaux.Aide" + Le.Id, () => "Clic : appelle " + Le.Nom + "\nSe fabrique dès que ce boss a été battu.");

		public override void SetDefaults()
		{
			(Item.width, Item.height, Item.maxStack, Item.rare, Item.value) = (28, 28, 99, ItemRarityID.Orange, 0);
		}

		public override void AddRecipes()
		{
			Recipe r = CreateRecipe();
			foreach (var (o, n) in Le.Prix)
				if (o == ItemID.IronBar) r.AddRecipeGroup(RecipeGroupID.IronBar, n); else r.AddIngredient(o, n);
			r.AddTile(Le.Atelier);
			if (Contrat) r.AddCondition(Language.GetOrRegister("Mods.Foueville.Patron.Apres", () => "Seigneur de la Lune battu"), () => NPC.downedMoonlord);
			else r.AddCondition(Language.GetOrRegister("Mods.Foueville.Sceaux.Battu", () => "Boss déjà battu"), () => Le.Battu());
			r.Register();
		}
	}

	public class MainAuSceau : ModPlayer
	{
		private static bool _tenu;
		public override void PostUpdate()
		{
			if (Main.dedServ || Player.whoAmI != Main.myPlayer) return;
			bool clic = Main.mouseLeft || Main.mouseRight, neuf = clic && !_tenu;
			_tenu = clic;
			if (!neuf || !Jeu.Pret || Player.dead || Main.playerInventory || Fenetres.Ouverte != Fenetres.Sorte.Rien || Saisie.Ouverte || Main.drawingPlayerChat || Main.ingameOptionsWindow) return;
			if (Player.HeldItem.ModItem is Sceau s) Sceaux.Utiliser(s.Le, Player.HeldItem);
		}
	}
}
