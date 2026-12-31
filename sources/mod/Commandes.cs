using System;
using Microsoft.Xna.Framework;
using Terraria.ModLoader;

namespace Foueville
{
	public abstract class CommandeSimple : ModCommand
	{
		public override CommandType Type => CommandType.Chat;
		public override string Usage => "/" + Command;
		protected abstract void Faire(string[] a);

		public override void Action(CommandCaller c, string input, string[] a)
		{
			if (Jeu.Pret)
				Faire(a);
			else
				Jeu.Dire("Il faut être dans un monde 3D.", Jeu.Rouge);
		}
	}

	public class CmdHome : CommandeSimple { public override string Command => "home"; public override string Description => "Retourner à ta maison"; protected override void Faire(string[] a) => Voyages.Local.Maison(); }
	public class CmdSetHome : CommandeSimple { public override string Command => "sethome"; public override string Description => "Enregistrer ta maison ici (une seule)"; protected override void Faire(string[] a) => Voyages.Local.PoserMaison(); }
	public class CmdSpawn : CommandeSimple { public override string Command => "spawn"; public override string Description => "Aller au spawn"; protected override void Faire(string[] a) => Voyages.Local.Spawn(); }
	public class CmdBack : CommandeSimple { public override string Command => "back"; public override string Description => "Retourner à ta dernière mort"; protected override void Faire(string[] a) => Voyages.Local.Retour(); }
	public class CmdTpa : CommandeSimple { public override string Command => "tpa"; public override string Usage => "/tpa <joueur>"; public override string Description => "Demander à rejoindre un joueur"; protected override void Faire(string[] a) => Demande(a, false); internal static void Demande(string[] a, bool ici) { if (a.Length == 0) Jeu.Dire("Il manque le nom du joueur.", Jeu.Rouge); else Voyages.Local.Demander(string.Join(" ", a), ici); } }
	public class CmdTpaHere : CommandeSimple { public override string Command => "tpahere"; public override string Usage => "/tpahere <joueur>"; public override string Description => "Demander à un joueur de venir"; protected override void Faire(string[] a) => CmdTpa.Demande(a, true); }
	public class CmdTpAccept : CommandeSimple { public override string Command => "tpaccept"; public override string Description => "Accepter la demande"; protected override void Faire(string[] a) => Voyages.Local.Repondre(true); }
	public class CmdTpDeny : CommandeSimple { public override string Command => "tpdeny"; public override string Description => "Refuser la demande"; protected override void Faire(string[] a) => Voyages.Local.Repondre(false); }

	public class CmdFoue : CommandeSimple
	{
		public override string Command => "foue";
		public override string Usage => "/foue village | event | fin | statut | zone <rayon> | libre";
		public override string Description => "Gérer Foueville (hôte)";

		protected override void Faire(string[] a)
		{
			string quoi = a.Length > 0 ? a[0] : "statut";
			var (x, y, z) = Jeu.Bloc(Jeu.Pos);
			if (quoi != "statut" && !Etat.Chef)
			{
				Jeu.Dire("Réservé à celui qui héberge la partie.", Jeu.Rouge);
				return;
			}
			switch (quoi)
			{
				case "village":
					if (Etat.Fonde)
						Jeu.Dire("Le village existe déjà.", Jeu.Rouge);
					else if (!Village.Occupe)
						Village.Fonder();
					break;
				case "event":
					Etat.EventOuvert = true;
					Etat.Partager();
					Jeu.Dire("Event ouvert : les boss peuvent apparaître.", Jeu.Vert);
					break;
				case "fin":
					Etat.EventOuvert = false;
					Etat.BossVerrouilles = true;
					Etat.Partager();
					Jeu.Dire("Event terminé : les boss sont de nouveau bloqués.", Jeu.Or);
					break;
				case "zone":
					int rayon = 12;
					if (a.Length > 1 && !int.TryParse(a[1], out rayon))
					{
						Jeu.Dire(Usage, Jeu.Rouge);
						return;
					}
					(Etat.X, Etat.Z, Etat.Sol, Etat.Rayon) = (x, z, y - 1, Math.Clamp(rayon, 1, 200));
					Etat.Partager();
					Jeu.Dire($"Zone protégée : {Etat.Rayon} blocs autour de toi.", Jeu.Vert);
					break;
				case "libre":
					Etat.Rayon = 0;
					Etat.Partager();
					Jeu.Dire("Protection retirée.", Jeu.Or);
					break;
				case "statut":
					Jeu.Dire($"Position {x} {y} {z}. " + (Etat.ZoneExiste ? $"Spawn protégé sur {Etat.Rayon} blocs." : "Aucune zone protégée."));
					Jeu.Dire($"Village : {Village.Debout} maisons sur {Village.Total}. Boss : " + (!Etat.BossVerrouilles ? "libres" : Etat.EventOuvert ? "event ouvert" : "bloqués hors event") + ".");
					break;
				default:
					Jeu.Dire(Usage, Jeu.Rouge);
					break;
			}
		}
	}
}
