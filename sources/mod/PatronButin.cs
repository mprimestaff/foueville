using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;

namespace Foueville
{
	// Ce que laisse le Grand Patron.
	public abstract class ObjetDuPatron : ModItem
	{
		protected abstract string Nom { get; }
		protected abstract string Aide { get; }
		public override string Texture => "Foueville/Images/" + Name;
		public override LocalizedText DisplayName => Language.GetOrRegister("Mods.Foueville.Patron." + Name, () => Nom);
		public override LocalizedText Tooltip => Language.GetOrRegister("Mods.Foueville.Patron." + Name + "Aide", () => Aide);
	}

	public class CanneDuPatron : ObjetDuPatron
	{
		protected override string Nom => "Canne du Patron";
		protected override string Aide => "Lance un chapeau qui poursuit les ennemis et les traverse\n« On se voit dans mon bureau. »";
		public override void SetDefaults()
		{
			Item.CloneDefaults(ItemID.InfluxWaver);
			(Item.width, Item.height, Item.damage, Item.useTime, Item.useAnimation, Item.knockBack, Item.crit, Item.rare, Item.autoReuse, Item.value) = (40, 40, 205, 17, 17, 6f, 10, ItemRarityID.Red, true, Item.sellPrice(gold: 25));
			Item.shoot = ModContent.ProjectileType<TirChapeau>();
		}
	}

	public class Agrafeuse : ObjetDuPatron
	{
		protected override string Nom => "Agrafeuse lourde";
		protected override string Aide => "Tire de grosses agrafes, avec n'importe quelles balles\nUne chance sur deux de ne pas consommer de munition\n« Tout doit être agrafé avant midi. »";
		public override void SetDefaults()
		{
			Item.CloneDefaults(ItemID.Megashark);
			(Item.width, Item.height, Item.damage, Item.useTime, Item.useAnimation, Item.shootSpeed, Item.knockBack, Item.crit, Item.rare, Item.value) = (52, 28, 82, 6, 6, 15f, 2.5f, 8, ItemRarityID.Red, Item.sellPrice(gold: 25));
		}
		public override bool CanConsumeAmmo(Item munition, Player j) => Main.rand.NextBool(2);
		public override void ModifyShootStats(Player j, ref Vector2 ou, ref Vector2 vers, ref int type, ref int degats, ref float recul) => type = ModContent.ProjectileType<TirAgrafe>();
	}

	public class Tampon : ObjetDuPatron
	{
		protected override string Nom => "Tampon « Refusé »";
		protected override string Aide => "Tamponne les ennemis à distance\n« Votre demande a bien été étudiée. »";
		public override void SetDefaults()
		{
			Item.CloneDefaults(ItemID.NebulaBlaze);
			(Item.width, Item.height, Item.damage, Item.mana, Item.useTime, Item.useAnimation, Item.crit, Item.rare, Item.value) = (56, 32, 165, 11, 14, 14, 8, ItemRarityID.Red, Item.sellPrice(gold: 25));
			(Item.shoot, Item.noUseGraphic) = (ModContent.ProjectileType<TirTampon>(), false);
		}
	}

	public class BadgeMiniCorp : ObjetDuPatron
	{
		protected override string Nom => "Badge MiniCorp";
		protected override string Aide => "+12 % de dégâts\n+2 créatures invoquées\n+8 % de vitesse de déplacement\n« Accès à tous les étages. »";
		public override void SetDefaults()
		{
			(Item.width, Item.height, Item.accessory, Item.defense, Item.rare, Item.value) = (28, 32, true, 6, ItemRarityID.Red, Item.sellPrice(gold: 20));
		}
		public override void UpdateAccessory(Player j, bool cache)
		{
			j.GetDamage(DamageClass.Generic) += 0.12f;
			j.maxMinions += 2;
			j.moveSpeed += 0.08f;
		}
	}

	public class PartsSociales : ObjetDuPatron
	{
		protected override string Nom => "Parts sociales de MiniCorp";
		protected override string Aide => "+15 % de dégâts et +10 % de chances de coup critique\n+40 points de vie\n« Vous êtes propriétaire de 0,01 % de la société. »";
		public override void SetDefaults() => (Item.width, Item.height, Item.accessory, Item.defense, Item.rare, Item.value) = (30, 32, true, 8, ItemRarityID.Purple, Item.sellPrice(gold: 50));
		public override void UpdateAccessory(Player j, bool cache)
		{
			j.GetDamage(DamageClass.Generic) += 0.15f;
			j.GetCritChance(DamageClass.Generic) += 10f;
			j.statLifeMax2 += 40;
		}
	}

	[AutoloadEquip(EquipType.Head)]
	public class ChapeauDePaille : ObjetDuPatron
	{
		public static int Place = -1;
		protected override string Nom => "Chapeau de paille du Patron";
		protected override string Aide => "Il est à toi, maintenant.";
		public override void SetStaticDefaults()
		{
			Place = Item.headSlot;
			if (Place > 0) ArmorIDs.Head.Sets.DrawHatHair[Place] = true;
		}
		public override void SetDefaults()
		{
			(Item.width, Item.height, Item.vanity, Item.rare, Item.value) = (36, 24, true, ItemRarityID.Red, Item.sellPrice(gold: 10));
		}
	}
}
