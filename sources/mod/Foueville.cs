using System.IO;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace Foueville
{
	public class Foueville : Mod
	{
		public static Foueville Moi => ModContent.GetInstance<Foueville>();

		public override void HandlePacket(BinaryReader r, int de)
		{
			byte sorte = r.ReadByte();
			switch (sorte)
			{
				case 1: Etat.Recevoir(r, de); break;
				case 16: Lots.Recevoir(r); break;
				case 17: Armees.Recevoir(r); break;
				case 2: Voyages.Recevoir(r, de); break;
				case 3: Factions.RecevoirTout(r); break;
				case 4: Factions.RecevoirDemande(r, de); break;
				case 5: Factions.RecevoirMessage(r); break;
				case 6: Factions.RecevoirIdentite(r, de); break;
				case 8: Factions.RecevoirDroits(r); break;
				case 7: Factions.RecevoirCoup(r, de); break;
				case 10: Admin.Recevoir(r, de); break;
				case 12: Factions.RecevoirInvitation(r); break;
				case 11: Prive.Recevoir(r, de); break;
				case 15: Renfort.Recevoir(r); break;
				case 14: Sceaux.Recevoir(r, de); break;
				case 13: Village.Recevoir(r, de); break;
				case 19: Golf.Recevoir(r, de); break;
				case 20: CerfsVolants.Recevoir(r, de); break;
				case 18: Voix.Recevoir(r, de); break;
				case 24: Humeur.Recevoir(r, de); break;
				case 22: CombatDuPatron.Recevoir(r); break;
				case 21: SecondeMain.Recevoir(r, de); break;
				case 9: Skins.Recevoir(r, de); break;
				case 25: Persos.Recevoir(r, de); break;
			}
		}
	}
}
