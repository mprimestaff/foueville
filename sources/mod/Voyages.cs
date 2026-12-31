using System;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace Foueville
{
	// /home, /spawn, /back et /tpa : il faut rester immobile, et rien ne marche en combat.
	public class Voyages : ModPlayer
	{
		private const int Attente = 180, Combat = 300, Expire = 3600;
		private const byte Demande = 0, Oui = 1, Non = 2;

		private TagCompound _maisons = new(), _reperes = new();
		private const int MaxReperes = 10;
		private Vector3? _mort, _vers;
		private int _versJoueur = -1, _reste, _coup = -Combat, _demandeur = -1, _demandeTemps;
		private bool _faireVenir;
		private string _nomVoyage;
		private Vector3 _depart;

		public static Voyages Local => Main.LocalPlayer.GetModPlayer<Voyages>();
		public string DemandeRecue => _demandeur >= 0 ? Main.player[_demandeur].name + (_faireVenir ? " veut te faire venir" : " veut venir à toi") : null;

		private static string Monde => Main.ActiveWorldFileData?.UniqueId.ToString() ?? "?";

		public override void SaveData(TagCompound t) { t["maisons"] = _maisons; t["reperes"] = _reperes; }
		public override void LoadData(TagCompound t) { _maisons = t.GetCompound("maisons") ?? new TagCompound(); _reperes = t.GetCompound("reperes") ?? new TagCompound(); }

		// Repères du joueur, pour lui seul : ceux qu'il pose, sa maison et sa dernière mort.
		private static readonly Color[] Teintes = { new(120, 200, 255), new(255, 190, 110), new(200, 150, 255), new(140, 240, 200), new(255, 150, 200) };
		public System.Collections.Generic.IEnumerable<(string nom, Vector3 ou, Color c)> Reperes
		{
			get
			{
				foreach (var x in MesReperes) yield return x;
				if (MaisonIci is { } h) yield return ("Maison", h, Jeu.Vert);
				if (_mort is { } p && !_retrouvee) yield return ("Mort", p, Jeu.Rouge);
			}
		}
		public System.Collections.Generic.IEnumerable<(string nom, Vector3 ou, Color c)> MesReperes
		{
			get
			{
				int i = 0;
				foreach (var (nom, v) in _reperes.GetCompound(Monde))
					if (v is int[] { Length: 3 } m) yield return (nom, new Vector3(m[0] + 0.5f, m[1], m[2] + 0.5f), Teintes[i++ % Teintes.Length]);
			}
		}
		public Vector3? MortIci => _mort;
		private bool _retrouvee;

		public void Repere(string[] a)
		{
			TagCompound ici = _reperes.GetCompound(Monde);
			bool suppr = a.Length > 1 && a[0] == "suppr";
			string nom = string.Join(" ", suppr ? a.Skip(1) : a).Trim();
			if (nom == "") { Jeu.Dire(ici.Count == 0 ? "Donne un nom à ce repère." : "Tes repères : " + string.Join(", ", ici.Select(x => x.Key)) + ".", Jeu.Or); return; }
			if (suppr)
			{
				string la = ici.Select(x => x.Key).FirstOrDefault(x => x.Equals(nom, StringComparison.OrdinalIgnoreCase));
				if (la == null) Jeu.Dire("Pas de repère à ce nom.", Jeu.Rouge);
				else { ici.Remove(la); _reperes[Monde] = ici; Jeu.Dire($"Repère « {la} » enlevé.", Jeu.Vert); }
				return;
			}
			if (nom.Length > 20) nom = nom[..20];
			if (!ici.ContainsKey(nom) && ici.Count >= MaxReperes) { Jeu.Dire($"{MaxReperes} repères au maximum. Enlèves-en un dans le menu.", Jeu.Rouge); return; }
			var (x, y, z) = Jeu.Bloc(Jeu.Pos + new Vector3(0, 0.1f, 0));
			ici[nom] = new[] { x, y, z };
			_reperes[Monde] = ici;
			Jeu.Dire($"Repère « {nom} » posé. Tu le vois sur la carte et à l'écran.", Jeu.Vert);
		}
		public override void OnEnterWorld() { _mort = null; Arreter(); _demandeur = -1; }

		public override void OnHurt(Player.HurtInfo info)
		{
			_coup = (int)Main.GameUpdateCount;
			if (_reste > 0 && Player.whoAmI == Main.myPlayer)
			{
				Arreter();
				Jeu.Dire("Téléportation annulée : tu as été touché.", Jeu.Rouge);
			}
		}

		public override void Kill(double degats, int sens, bool pvp, PlayerDeathReason raison)
		{
			if (Player.whoAmI == Main.myPlayer && Jeu.Pret)
			{
				(_mort, _retrouvee) = (Jeu.Pos, false);
				var (x, y, z) = Jeu.Bloc(Jeu.Pos);
				Jeu.Dire($"Tu es mort en {x} {y} {z}. Touche {Clavier.Touche("Foueville/MenuJeu")} pour y retourner.", Jeu.Or);
			}
		}

		private void Arreter() { _reste = 0; _vers = null; _versJoueur = -1; }

		public void PoserMaison()
		{
			var (x, y, z) = Jeu.Bloc(Jeu.Pos + new Vector3(0, 0.1f, 0));
			if (Etat.Contient(x, z))
			{
				Jeu.Dire("Ta maison doit être en dehors du spawn.", Jeu.Rouge);
				return;
			}
			if (!Factions.PeutConstruire(Identite.Moi, x, z))
			{
				Jeu.Dire($"Tu es chez {Factions.Ici(x, z).Nom}. Pose ta maison ailleurs.", Jeu.Rouge);
				return;
			}
			_maisons[Monde] = new[] { x, y, z };
			Jeu.Dire("Maison enregistrée. Tu peux y revenir depuis le menu.", Jeu.Vert);
		}

		public Vector3? MaisonIci => _maisons.TryGet(Monde, out int[] m) && m.Length == 3 ? new Vector3(m[0] + 0.5f, m[1], m[2] + 0.5f) : null;

		public void Maison()
		{
			if (_maisons.TryGet(Monde, out int[] m) && m.Length == 3)
				Partir(new Vector3(m[0] + 0.5f, m[1], m[2] + 0.5f), "ta maison");
			else
				Jeu.Dire("Tu n'as pas de maison. Pose-la depuis le menu.", Jeu.Rouge);
		}

		public void Retour()
		{
			if (_mort is { } p)
				Partir(p, "ta dernière mort");
			else
				Jeu.Dire("Tu n'es pas encore mort dans cette partie.", Jeu.Rouge);
		}

		public void Spawn() => Partir(null, "le spawn");

		private bool Libre()
		{
			string non = Player.dead ? "Tu es mort." : Jeu.BossPresent ? "Impossible pendant un boss." : (int)Main.GameUpdateCount - _coup < Combat ? "Impossible en combat. Attends quelques secondes." : null;
			if (non != null)
				Jeu.Dire(non, Jeu.Rouge);
			return non == null;
		}

		private void Partir(Vector3? ou, string nom, int joueur = -1)
		{
			if (!Libre())
				return;
			(_vers, _versJoueur, _nomVoyage, _reste, _depart) = (ou, joueur, nom, Attente, Jeu.Pos);
			Jeu.Dire($"Départ vers {nom} dans 3 secondes. Ne bouge pas.", Jeu.Or);
		}

		public override void PostUpdate()
		{
			if (Player.whoAmI != Main.myPlayer || Main.dedServ || !Jeu.Pret)
				return;
			if (!_retrouvee && !Player.dead && _mort is { } tombe && Vector3.DistanceSquared(tombe, Jeu.Pos) < 25f) _retrouvee = true;
			if (_demandeur >= 0 && (--_demandeTemps <= 0 || !Main.player[_demandeur].active))
				_demandeur = -1;
			if (_reste <= 0)
				return;
			if (Vector3.DistanceSquared(_depart, Jeu.Pos) > 0.6f)
			{
				Arreter();
				Jeu.Dire("Téléportation annulée : tu as bougé.", Jeu.Rouge);
				return;
			}
			if (--_reste > 0)
				return;
			Vector3? but = _versJoueur >= 0 ? Jeu.PosDe(_versJoueur) : _vers;
			if (_versJoueur >= 0 && but == null)
				Jeu.Dire("Ce joueur n'est plus là.", Jeu.Rouge);
			else
			{
				if (but is { } p)
					Jeu.Aller(p);
				else
					Jeu.AllerAuSpawn();
				Player.immune = true;
				Player.immuneTime = Math.Max(Player.immuneTime, 180);
				Jeu.Dire($"Te voilà : {_nomVoyage}.", Jeu.Vert);
			}
			Arreter();
		}

		public void Demander(string nom, bool faireVenir)
		{
			if (Main.netMode == NetmodeID.SinglePlayer)
			{
				Jeu.Dire("Il faut être à plusieurs pour utiliser le tpa.", Jeu.Rouge);
				return;
			}
			Player j = Main.player.FirstOrDefault(p => p.active && p.whoAmI != Main.myPlayer && p.name.StartsWith(nom, StringComparison.OrdinalIgnoreCase));
			if (j == null)
				Jeu.Dire("Joueur introuvable : " + nom, Jeu.Rouge);
			else if (Libre())
			{
				Envoyer(Demande, j.whoAmI, faireVenir);
				Jeu.Dire("Demande envoyée à " + j.name + ".", Jeu.Vert);
			}
		}

		public void Repondre(bool oui)
		{
			if (_demandeur < 0)
			{
				Jeu.Dire("Aucune demande en attente.", Jeu.Rouge);
				return;
			}
			int d = _demandeur;
			_demandeur = -1;
			Envoyer(oui ? Oui : Non, d, _faireVenir);
			if (oui && _faireVenir)
				Partir(null, Main.player[d].name, d);
			else
				Jeu.Dire(oui ? Main.player[d].name + " arrive." : "Demande refusée.", oui ? Jeu.Vert : Jeu.Or);
		}

		private static void Envoyer(byte sorte, int a, bool faireVenir)
		{
			ModPacket p = Foueville.Moi.GetPacket();
			p.Write((byte)2); p.Write(sorte); p.Write((byte)a); p.Write((byte)Main.myPlayer); p.Write(faireVenir);
			p.Send();
		}

		public static void Recevoir(BinaryReader r, int de)
		{
			byte sorte = r.ReadByte(), a = r.ReadByte(), qui = r.ReadByte();
			bool faireVenir = r.ReadBoolean();
			if (Main.netMode == NetmodeID.Server)
			{
				if (!Main.player[a].active)
					return;
				ModPacket p = Foueville.Moi.GetPacket();
				p.Write((byte)2); p.Write(sorte); p.Write(a); p.Write((byte)de); p.Write(faireVenir);
				p.Send(a);
				return;
			}
			Voyages moi = Local;
			string nom = Main.player[qui].name;
			if (sorte == Demande)
			{
				(moi._demandeur, moi._faireVenir, moi._demandeTemps) = (qui, faireVenir, Expire);
				Jeu.Dire(moi.DemandeRecue + $". {Clavier.Touche("Foueville/AccepterTpa")} pour accepter, {Clavier.Touche("Foueville/RefuserTpa")} pour refuser.", Jeu.Or);
			}
			else if (sorte == Non)
				Jeu.Dire(nom + " a refusé.", Jeu.Rouge);
			else if (faireVenir)
				Jeu.Dire(nom + " arrive.", Jeu.Vert);
			else
				moi.Partir(null, nom, qui);
		}
	}
}
