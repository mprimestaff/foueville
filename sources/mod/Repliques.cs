using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Terraria;
using Terraria.ModLoader;

namespace Foueville
{
	// Tout ce que dit le Grand Patron. Son histoire : Terraria était plat, parfait, et quelqu'un a osé y mettre du relief.
	// Chaque réplique a une clé ; sa voix est dans Sons/Voix/<clé>.ogg. « {0} » est le pseudo d'un joueur : il s'écrit, la voix dit « vous ».
	public static class Repliques
	{
		public static readonly Dictionary<string, string> Textes = new()
		{
			// Ses apparitions, à la mort de chaque boss
			["boss50"] = "QUI A OSÉ TOUCHER À MON SLIME ! Je vois le DESSUS ! On ne doit PAS voir le dessus !",
			["boss4"] = "MON ŒIL ! Vous êtes allés voir DERRIÈRE mon œil ! PFFF ! C'est dégoûtant !",
			["boss13"] = "MON VER ! Il allait TOUT DROIT, mon ver ! Et maintenant il prend des VIRAGES !",
			["boss266"] = "MON CERVEAU ! Enfin, pas le mien. RENDEZ-LE-MOI QUAND MÊME !",
			["boss222"] = "AÏE ! Une abeille m'a piqué dans le DOS ! Je n'avais même PAS de dos, avant !",
			["boss35"] = "QUI A REGARDÉ DERRIÈRE SON CRÂNE ! Je ne l'avais pas DESSINÉ, l'arrière ! La HONTE !",
			["boss668"] = "UN CERF ! Vous avez tué un CERF ! Il était à moi, ce cerf ?",
			["boss113"] = "VOUS AVEZ CONTOURNÉ MON MUR ! C'est un MUR ! On ne CONTOURNE PAS un MUR !",
			["boss657"] = "Il y a de la gelée PARTOUT ! PFFF ! Qui va nettoyer ? HEIN ? QUI ?",
			["boss125"] = "J'AVAIS DIT PAS DEUX YEUX ! Avec deux yeux, on voit en RELIEF !",
			["boss134"] = "QUATRE-VINGTS MORCEAUX ! J'ai payé QUATRE-VINGTS MORCEAUX en 3D ! Et vous me le CASSEZ !",
			["boss127"] = "ON NE VOIT PLUS SES QUATRE BRAS ! Il faut TOURNER AUTOUR pour les compter ! PFFF ! J'ai la tête qui tourne !",
			["boss262"] = "QUI A OSÉ ARROSER MA PLANTE ! PFFF ! Elle est ÉNORME !",
			["boss245"] = "IL TENAIT AVEC DU SCOTCH ! De face, ça ne se voyait PAS ! Vous avez TOUT gâché !",
			["boss370"] = "UN COCHON ! AVEC DES AILES ! ET UN AILERON ! En 2D, PERSONNE ne posait de questions !",
			["boss636"] = "Elle est MAGNIFIQUE en 3D ! NON ! Je n'ai RIEN dit ! C'est AFFREUX !",
			["boss439"] = "ILS CHANTAIENT ! Ils étaient TRANQUILLES ! Et vous tapez sur des gens qui CHANTENT !",
			["boss398"] = "ÇA SUFFIT ! DANS MON BUREAU ! TOUT DE SUITE !",
			["encore0"] = "ENCORE LUI ! Il venait juste de se RASSEOIR !",
			["encore1"] = "VOUS L'AVEZ DÉJÀ TUÉ ! PFFF ! On a COMPRIS !",
			["encore2"] = "JE VENAIS DE LE RÉPARER ! La peinture n'était même pas SÈCHE !",
			["encore3"] = "MAIS LÂCHEZ-LE ! LÂCHEZ-LE !",
			["etage1"] = "PLUS QU'UN SEUL ! Et après, c'est MOI !",
			["contrat"] = "SIGNEZ LE CONTRAT ! ET MONTEZ !",
			["retraite"] = "JE SUIS À LA RETRAITE ! LAISSEZ-MOI DORMIR !",
			// Le combat
			["arrivee"] = "QUI A OSÉ METTRE MON JEU EN 3D ! C'est VOUS ? C'EST VOUS !",
			["phase1"] = "ARRÊTEZ DE ME TOURNER AUTOUR ! PFFF ! Je vais vous ENLEVER les côtés, moi !",
			["phase2"] = "J'EN AI ASSEZ ! J'APLATIS TOUT ! LE CIEL ! LES ARBRES ! ET VOUS !",
			["plat0"] = "TOUT LE MONDE EN 2D !",
			["plat1"] = "AAAH ! C'est PLAT ! C'est BEAU !",
			["plat2"] = "À GAUCHE ! À DROITE ! ET C'EST TOUT !",
			["relief0"] = "NON ! NON NON NON ! REVENEZ !",
			["relief1"] = "QUI A REMIS LA 3D ! QUI !",
			["relief2"] = "MON ÉCRAN ! Il était NEUF !",
			["pique0"] = "{0} ! ARRÊTEZ DE PASSER SUR LES CÔTÉS ! Il n'y a PAS de côtés !",
			["pique1"] = "J'AI VU VOTRE DOS, {0} ! PFFF ! Je n'avais rien DEMANDÉ !",
			["pique2"] = "ARRÊTEZ DE BOUGER LA CAMÉRA ! Je vais VOMIR !",
			["pique3"] = "DEUX TOUCHES ! Il y avait DEUX touches ! Et vous étiez CONTENTS !",
			["pique4"] = "AÏE ! Mon DOS ! C'est VOTRE faute, si j'ai un dos !",
			["pique5"] = "{0} ! C'est quoi, cette OMBRE ? RANGEZ-MOI ÇA !",
			["pique6"] = "QUI A MIS UN COFFRE DERRIÈRE UN ARBRE ! J'ai cherché DEUX HEURES !",
			["pique7"] = "PAS DERRIÈRE MOI ! PAS DERRIÈRE !",
			["pique8"] = "QUINZE ANS, {0} ! Il est resté plat QUINZE ANS !",
			["pique9"] = "LA 3D, ÇA NE SERT À RIEN ! PFFF ! C'est comme les YOYOS !",
			["pique10"] = "IL Y EN A PARTOUT ! Il y en a même AU-DESSUS !",
			["pique11"] = "{0} ! REVENEZ ICI ! NON ! PAS LÀ ! ICI !",
			["pique12"] = "MES MAINS ! Pourquoi elles sont ÉNORMES !",
			["pique13"] = "QUI A INVENTÉ L'AXE Z ! JE VEUX UN NOM !",
			["pique14"] = "PFFF ! PFFF ! Je ne suis PAS fatigué !",
			["pause0"] = "PFFF ! STOP ! Je bois mon café !",
			["pause1"] = "ATTENDEZ ! Attendez ! Mon café !",
			["final"] = "TRENTE SECONDES ! Dans trente secondes, votre jeu, c'est une CRÊPE !",
			["agonie"] = "AÏE ! Mon DOS ! J'ai un DOS !",
			["reprise"] = "ENCORE VOUS ! PFFF ! On recommence TOUT !",
			["vide"] = "IL N'Y A PLUS PERSONNE ? Je compte jusqu'à VINGT !",
			["parti"] = "PFFF ! JE FERME !",
			["mort0"] = "ET VOILÀ ! {0} est tout PLAT ! C'est MIEUX, non ?",
			["mort1"] = "{0} ! DEBOUT ! Bon. Au SUIVANT !",
			["mort2"] = "HA HA ! {0} est une CRÊPE !",
			["mort3"] = "PFFF ! Il va ENCORE falloir recruter !",
			["vire"] = "{0} ! VOUS ÊTES VIRÉ ! DEHORS !",
			["fin"] = "Oh. C'est joli, la profondeur. NE LE DITES À PERSONNE !",
			// La vie du serveur, la tour, les failles, la revanche et le rachat
			["tour"] = "REGARDEZ MA TOUR ! Elle est HAUTE ! Pfff ! Elle est en 3D.",
			["mortchute"] = "TOMBÉ ! Il est TOMBÉ ! En 2D, ça n'arrivait JAMAIS !",
			["mortlave"] = "DANS LA LAVE ! Pfff ! Elle est ORANGE, la lave ! Ça se VOIT !",
			["mortnoye"] = "NOYÉ ! Dans MON eau ! Et qui va la CHANGER ?",
			["mortslime"] = "IL A PERDU CONTRE UN SLIME ! C'est une boule de GELÉE !",
			["mortboum"] = "IL A EXPLOSÉ ! TOUT SEUL ! FORMIDABLE !",
			["mortautre0"] = "ENCORE UN MORT ! Et qui remplit les PAPIERS ? C'est MOI !",
			["mortautre1"] = "DEBOUT ! On ne meurt pas pendant les heures de BUREAU !",
			["mortautre2"] = "Il est mort ? Pfff ! Il avait RENDEZ-VOUS, en plus !",
			["mortpvp"] = "PAS DE BAGARRE ! Pas dans mes COULOIRS ! Qui a gagné ?",
			["bati0"] = "QUI A CONSTRUIT CETTE HORREUR ! Il y a des murs sur les CÔTÉS !",
			["bati1"] = "C'est quoi, ce BÂTIMENT ? Vous avez un PERMIS ?",
			["bati2"] = "ENCORE UNE MAISON ! Une boîte en TERRE, ça suffisait TRÈS BIEN !",
			["creuse"] = "ARRÊTEZ DE CREUSER ! Vous êtes dans MA CAVE !",
			["dodo"] = "IL DORT ! Il est PAYÉ, et il DORT !",
			["guerre"] = "UNE GUERRE ! Qui a SIGNÉ ça ? Ah. C'est moi.",
			["nuit"] = "IL FAIT NUIT ! ÉTEIGNEZ LES TORCHES ! Ça coûte CHER !",
			["pluie"] = "IL PLEUT ! Elle tombe de PARTOUT, cette pluie !",
			["afk"] = "HÉ ! Il ne bouge PLUS ! Il est CASSÉ ?",
			["bonjour"] = "VOUS ! Vous êtes en RETARD !",
			["pire"] = "LE PIRE EMPLOYÉ DE LA SEMAINE ! Applaudissez ! NON ! N'applaudissez PAS !",
			["mission0"] = "J'AI DU TRAVAIL POUR VOUS ! Ne faites pas cette TÊTE !",
			["mission1"] = "C'est FAIT ? DÉJÀ ? Vous avez TRICHÉ !",
			["mission2"] = "Pfff ! C'est bien. NON ! Je n'ai RIEN dit !",
			["mission3"] = "CE N'EST PAS FINI ! Revenez quand c'est FINI !",
			["achat"] = "VOUS ACHETEZ ? Enfin une BONNE idée !",
			["pauvre"] = "VOUS N'AVEZ PAS DE SOUS ! SORTEZ DE MA BOUTIQUE !",
			["faille0"] = "UN MORCEAU DE MON JEU EST REDEVENU PLAT ! C'est MERVEILLEUX ! N'Y TOUCHEZ PAS !",
			["faille1"] = "SORTEZ DE LÀ ! C'est MON niveau !",
			["faille2"] = "MON COFFRE ! J'ai mis QUINZE ANS à le remplir !",
			["faille3"] = "ET VOILÀ ! Même en 2D, il TOMBE !",
			["rev0"] = "VOUS REVENEZ ? PARFAIT ! J'ai racheté TOUTES les actions !",
			["rev1"] = "CETTE FOIS, PAS DE PAUSE CAFÉ !",
			["rev2"] = "Bon. D'accord. Je prends ma RETRAITE ! POUR DE VRAI !",
			["att0"] = "J'AI RACHETÉ VOTRE VILLAGE ! Prenez vos affaires, et DEHORS !",
			["att1"] = "ENVOYEZ LES STAGIAIRES ! TOUS LES STAGIAIRES !",
			["att2"] = "PAS LA FONTAINE ! Ah, si ! LA FONTAINE !",
			["att3"] = "ENCORE ! ENVOYEZ-EN ENCORE !",
			["att4"] = "D'ACCORD ! D'ACCORD ! GARDEZ-LE, votre village ! Il est trop en RELIEF !",
			["att5"] = "IL EST À MOI ! Demain, je l'APLATIS !",
			["don0"] = "QUI VOUS A LAISSÉ ENTRER ! Vous avez un BADGE ?",
			["don1"] = "MON OPEN SPACE ! Ils TRAVAILLAIENT, ici ! Enfin, presque !",
			["don2"] = "PAS LA MACHINE À CAFÉ ! TOUT, SAUF LA MACHINE À CAFÉ !",
			["don3"] = "MES COMPTES ! NE REGARDEZ PAS MES COMPTES !",
			["don4"] = "VOUS AVEZ TAPÉ LE CHEF DE SERVICE ! Il était NUL, de toute façon.",
			["don5"] = "Bon. MONTEZ ! Mais ESSUYEZ VOS PIEDS !"
		};

		private static Dictionary<string, float> _durees;

		public static string Dire(string cle, string nom)
		{
			if (cle.StartsWith("etage") && int.TryParse(cle[5..], out int n) && n > 1) return $"IL VOUS EN RESTE {n} ! Et après, c'est MOI !";
			return Textes.TryGetValue(cle, out string t) ? string.Format(t, string.IsNullOrEmpty(nom) ? "vous" : nom) : cle;
		}

		// La durée de la voix, ou zéro si elle n'existe pas : le texte s'écrit alors à sa propre vitesse.
		public static float Duree(string cle)
		{
			if (_durees == null)
			{
				_durees = new();
				if (Foueville.Moi.FileExists("Modeles/voix.txt"))
					foreach (string l in System.Text.Encoding.UTF8.GetString(Foueville.Moi.GetFileBytes("Modeles/voix.txt")).Split('\n'))
						if (l.Trim().Split(' ') is { Length: 2 } a) _durees[a[0]] = float.Parse(a[1], CultureInfo.InvariantCulture);
			}
			return _durees.TryGetValue(cle, out float d) ? d : 0f;
		}

		public static void Vider() => _durees = null;
	}
}
