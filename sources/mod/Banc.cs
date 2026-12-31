using System;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.IO;
using Terraria.ModLoader;

namespace Foueville
{
	// Version des joueurs : les outils d'essai n'y sont pas. Il ne reste que l'écoute des commandes du serveur.
	public class Banc : ModSystem
	{
		private static string _dossier, _ordresServeur;
		public static void Noter(string t) { }

		public override void Load()
		{
			if (!Main.dedServ)
				return;
			_dossier = Path.Combine(Main.SavePath, "Foueville");
			_ordresServeur = Path.Combine(_dossier, "serveur.txt");
			Directory.CreateDirectory(_dossier);
			_ecoute = new System.Threading.Timer(_ => Ecouter(), null, 1000, 1000);
		}

		public override void Unload() { _ecoute?.Dispose(); _ecoute = null; }

		private static System.Threading.Timer _ecoute;

		// Serveur sans fenêtre : il lit ses commandes dans Foueville/serveur.txt et répond dans serveur-reponses.txt.
		// Comme la console du jeu, cela tourne à part, donc aussi quand personne n'est connecté.
		private static void Ecouter()
		{
			if (!File.Exists(_ordresServeur))
				return;
			string[] l;
			try { l = File.ReadAllLines(_ordresServeur); File.Delete(_ordresServeur); }
			catch (IOException) { return; }
			foreach (string c in l.Select(c => c.Trim()).Where(c => c.Length > 0))
			{
				string rep;
				try
				{
					switch (c.ToLowerInvariant())
					{
						case "sauvegarder": case "save": WorldFile.SaveWorld(); rep = "monde enregistré"; break;
						case "quitter": case "exit": rep = "fermeture"; Netplay.Disconnect = true; Terraria.Social.SocialAPI.Shutdown(); break;
						case "statut": rep = $"monde={Main.worldName} port={Netplay.ListenPort} joueurs={string.Join(",", Main.player.Where(p => p.active).Select(p => p.name))} factions={Factions.Toutes.Count} guerres={Factions.Guerres.Count} version={Foueville.Moi.Version}"; break;
						default: var r = new Reponse(); Main.ExecuteCommand(c, r); rep = r.Texte == "" ? "envoyé" : r.Texte; break;
					}
				}
				catch (Exception e) { rep = "ERREUR " + e.Message; }
				File.AppendAllText(Path.Combine(_dossier, "serveur-reponses.txt"), $"[{DateTime.Now:HH:mm:ss}] {c} : {rep}\n");
			}
		}

		private class Reponse : CommandCaller
		{
			public string Texte = "";
			public CommandType CommandType => CommandType.Console;
			public Player Player => null;
			public void Reply(string text, Color color = default) => Texte += (Texte == "" ? "" : " | ") + text;
		}
	}
}
