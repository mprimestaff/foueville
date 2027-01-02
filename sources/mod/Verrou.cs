using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace Foueville
{
	// Un personnage de Foueville ne vit que sur le serveur : on ne peut pas aller se remplir les poches en solo puis revenir.
	// « Jouer seul » utilise un personnage à part, qui ne peut pas entrer sur le serveur.
	// Le serveur note le temps de jeu de chaque perso. S'il revient avec plus de temps qu'à son départ, c'est qu'il a joué ailleurs : il reste dehors jusqu'à ce qu'un admin l'accepte.
	public class Verrou : ModPlayer
	{
		public bool Solo;
		public override void SaveData(TagCompound t) { if (Solo) t["solo"] = true; }
		public override void LoadData(TagCompound t) => Solo = t.ContainsKey("solo");
		public static bool EstSolo(Player j) => j.GetModPlayer<Verrou>().Solo;
		public override void OnEnterWorld() => Persos.Entrer(Solo);
	}

	public class Persos : ModSystem
	{
		private static readonly long Marge = TimeSpan.FromMinutes(3).Ticks, Neuf = TimeSpan.FromMinutes(30).Ticks;
		private static readonly TimeSpan Accueil = TimeSpan.FromDays(14); // au début, les persos déjà existants entrent tous

		// ---- Chez le joueur ----

		private static int _t = -1;
		private static string _dehors;
		public static readonly List<(string nom, int minutes)> Bloques = new(); // pour les admins

		public static void Entrer(bool solo)
		{
			(_t, _dehors) = (-1, null);
			Bloques.Clear();
			if (global::Foueville.Accueil.Officielle == "") return;
			if (Main.netMode == NetmodeID.SinglePlayer)
			{
				if (!solo) _dehors = "Ce perso vit sur le serveur de Foueville.\nIl ne peut pas jouer en solo : passe par « Jouer seul ».";
				else Jeu.Dire("Ici, tu joues ton perso solo. Celui du serveur reste sur Foueville.", Jeu.Or);
			}
			else if (Main.netMode == NetmodeID.MultiplayerClient)
			{
				bool chezNous = global::Foueville.Accueil.ChezNous;
				if (solo && chezNous) _dehors = "Ce perso est un perso solo.\nIl ne peut pas entrer sur Foueville.";
				else if (!solo && !chezNous) _dehors = "Ce perso vit sur le serveur de Foueville.\nIl ne peut pas aller sur un autre serveur.";
				else if (!solo) _t = 120;
			}
		}

		public override void OnWorldUnload() => (_t, _dehors) = (-1, null);

		public override void PostUpdateEverything()
		{
			if (Main.dedServ || Main.gameMenu) return;
			if (_dehors is { } raison)
			{
				_dehors = null;
				global::Foueville.Accueil.Refuser(raison);
				if (Main.netMode == NetmodeID.SinglePlayer) WorldGen.SaveAndQuit();
				else Netplay.Disconnect = true;
				return;
			}
			if (_t < 0 || Main.netMode != NetmodeID.MultiplayerClient || --_t > 0) return;
			_t = 60 * 30;
			ModPacket p = Foueville.Moi.GetPacket();
			p.Write((byte)25); p.Write(Main.ActivePlayerFileData?.GetPlayTime().Ticks ?? 0L);
			p.Send();
		}

		// ---- Sur le serveur ----

		public class Fiche { public string Nom { get; set; } = ""; public long Temps { get; set; } public long Essai { get; set; } }
		public class Carnet { public DateTime Ouvert { get; set; } = DateTime.UtcNow; public Dictionary<string, Fiche> Persos { get; set; } = new(); }
		private static Carnet _carnet;
		private static readonly bool[] _vu = new bool[256];
		private static string Fichier => Path.Combine(Main.SavePath, "Foueville", "persos.json");

		private static Carnet Tout()
		{
			if (_carnet != null) return _carnet;
			foreach (string f in new[] { Fichier, Fichier + ".avant" })
				try { if (File.Exists(f)) return _carnet = JsonSerializer.Deserialize<Carnet>(File.ReadAllText(f)) ?? new(); }
				catch (Exception e) { Foueville.Moi.Logger.Warn("Carnet des persos illisible : " + e.Message); }
			return _carnet = new();
		}

		private static void Garder()
		{
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(Fichier));
				File.WriteAllText(Fichier + ".tmp", JsonSerializer.Serialize(_carnet));
				if (File.Exists(Fichier)) File.Copy(Fichier, Fichier + ".avant", true);
				File.Move(Fichier + ".tmp", Fichier, true);
			}
			catch (Exception e) { Foueville.Moi.Logger.Warn("Carnet des persos non enregistré : " + e.Message); }
		}

		public override void Unload() => _carnet = null;
		public static void Partir(int j) { if (j is >= 0 and < 256) _vu[j] = false; }

		public static void Recevoir(BinaryReader r, int de)
		{
			if (Main.netMode == NetmodeID.MultiplayerClient)
			{
				int n = r.ReadByte();
				Bloques.Clear();
				for (int i = 0; i < n; i++) Bloques.Add((r.ReadString(), r.ReadInt32()));
				return;
			}
			long temps = r.ReadInt64();
			if (Main.netMode != NetmodeID.Server || de is < 0 or > 254 || Factions.IdDe(de) is not { } id) return;
			Carnet c = Tout();
			string nom = Main.player[de].name;
			string refus = _vu[de] ? null : Juger(c, id, nom, temps);
			if (refus != null)
			{
				Foueville.Moi.Logger.Info($"Perso refusé : {nom}, {TimeSpan.FromTicks(temps):g} de jeu, {TimeSpan.FromTicks(c.Persos.GetValueOrDefault(id)?.Temps ?? 0):g} connu.");
				Garder();
				NetMessage.BootPlayer(de, NetworkText.FromLiteral(refus));
				Prevenir();
				return;
			}
			if (!_vu[de])
			{
				_vu[de] = true;
				if (Main.countsAsHostForGameplay[de]) Envoyer(de);
			}
			if (!c.Persos.TryGetValue(id, out Fiche f)) c.Persos[id] = f = new Fiche();
			(f.Nom, f.Temps, f.Essai) = (nom, Math.Max(f.Temps, temps), 0);
			Garder();
		}

		// Rend la raison du refus, ou rien si le perso peut entrer.
		public static string Juger(Carnet c, string id, string nom, long temps)
		{
			if (c.Persos.TryGetValue(id, out Fiche f))
			{
				if (f.Temps == 0 && f.Essai > 0) { f.Essai = temps; return "Ce perso vient d'ailleurs.\nCrée un perso sur Foueville, ou demande à un admin de l'accepter."; }
				long trop = temps - f.Temps;
				if (trop <= Marge) return null;
				f.Essai = temps;
				return $"Ton perso a joué {(int)TimeSpan.FromTicks(trop).TotalMinutes} min ailleurs que sur Foueville.\nIl est bloqué : demande à un admin de l'accepter.";
			}
			if (temps <= Neuf || DateTime.UtcNow - c.Ouvert < Accueil) return null;
			c.Persos[id] = new Fiche { Nom = nom, Essai = temps };
			return "Ce perso vient d'ailleurs.\nCrée un perso sur Foueville, ou demande à un admin de l'accepter.";
		}

		public static string Accepter(string nom)
		{
			Fiche f = Tout().Persos.Values.FirstOrDefault(q => q.Essai > 0 && q.Nom.Equals(nom.Trim(), StringComparison.OrdinalIgnoreCase));
			if (f == null) return "Aucun perso bloqué à ce nom.";
			(f.Temps, f.Essai) = (f.Essai, 0);
			Garder();
			Prevenir();
			return f.Nom + " peut revenir avec son perso.";
		}

		private static void Prevenir() { for (int i = 0; i < 255; i++) if (Main.player[i].active && Main.countsAsHostForGameplay[i]) Envoyer(i); }

		private static void Envoyer(int a)
		{
			var l = Tout().Persos.Values.Where(f => f.Essai > 0).Take(20).ToList();
			ModPacket p = Foueville.Moi.GetPacket();
			p.Write((byte)25); p.Write((byte)l.Count);
			foreach (Fiche f in l) { p.Write(f.Nom); p.Write((int)TimeSpan.FromTicks(f.Essai - f.Temps).TotalMinutes); }
			p.Send(a);
		}
	}

	public class CmdPerso : ModCommand
	{
		public override CommandType Type => CommandType.Console;
		public override string Command => "perso";
		public override string Usage => "perso <joueur>";
		public override string Description => "Accepte un perso bloqué parce qu'il a joué ailleurs";
		public override void Action(CommandCaller c, string input, string[] a) => c.Reply(a.Length == 0 ? Usage : Persos.Accepter(string.Join(" ", a)));
	}
}
