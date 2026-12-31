using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;

// MCP local de Foueville : Claude parle au jeu par des fichiers, sur ce PC seulement. Rien n'écoute sur le réseau.
// Seuls les outils listés ici existent ; aucun ne lance de programme ni ne touche aux fichiers du joueur.
internal static class Program
{
	private static string _dossier = "";

	private static int Main(string[] a)
	{
		_dossier = Path.Combine(a.Length > 0 ? a[0] : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "Terraria", "tModLoader", "FouevilleJeu"), "Foueville");
		using var entree = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
		using var sortie = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
		while (entree.ReadLine() is { } l)
		{
			if (l.Trim().Length == 0) continue;
			JsonNode? id = null;
			try
			{
				JsonNode m = JsonNode.Parse(l)!;
				id = m["id"]?.DeepClone();
				if (id == null) continue;
				JsonNode? r = Repondre((string?)m["method"] ?? "", m["params"]);
				sortie.WriteLine((r != null ? new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = r } : new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = -32601, ["message"] = "méthode inconnue" } }).ToJsonString());
			}
			catch (Exception e) { sortie.WriteLine(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = -32603, ["message"] = e.Message } }.ToJsonString()); }
		}
		return 0;
	}

	private static readonly (string nom, string texte, (string nom, string type, string texte, bool requis)[] champs)[] Outils =
	{
		("etat", "État du jeu : menu ou partie, position, vie, objet en main, images par seconde.", Array.Empty<(string, string, string, bool)>()),
		("jouer", "Entre dans un monde avec un personnage qui existe déjà.", new[] { ("personnage", "string", "Nom du personnage", true), ("monde", "string", "Nom du monde", true) }),
		("quitter_monde", "Enregistre et revient au menu.", Array.Empty<(string, string, string, bool)>()),
		("commande", "Tape une commande de Foueville dans le jeu, par exemple /spawn, /home, /f claim ou /foue statut.", new[] { ("texte", "string", "La commande, commence par /", true) }),
		("aller", "Déplace le joueur au point donné.", new[] { ("x", "number", "", true), ("y", "number", "Hauteur", true), ("z", "number", "", true) }),
		("regarder", "Tourne la vue. En radians.", new[] { ("lacet", "number", "0 = vers Z négatif", true), ("tangage", "number", "Positif = vers le haut", true) }),
		("photo", "Prend une photo de l'écran du jeu.", Array.Empty<(string, string, string, bool)>()),
		("factions", "Liste les factions, leurs membres, leurs terrains et les guerres.", Array.Empty<(string, string, string, bool)>()),
		("serveur", "Ordre au serveur hébergé sur ce PC : statut, sauvegarder ou quitter.", new[] { ("ordre", "string", "statut, sauvegarder ou quitter", true) })
	};

	private static JsonNode? Repondre(string m, JsonNode? p) => m switch
	{
		"initialize" => new JsonObject { ["protocolVersion"] = (string?)p?["protocolVersion"] ?? "2024-11-05", ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() }, ["serverInfo"] = new JsonObject { ["name"] = "foueville", ["version"] = "1.0.0" } },
		"ping" => new JsonObject(),
		"tools/list" => new JsonObject { ["tools"] = new JsonArray(Outils.Select(o => (JsonNode)new JsonObject
		{
			["name"] = o.nom, ["description"] = o.texte,
			["inputSchema"] = new JsonObject
			{
				["type"] = "object",
				["properties"] = new JsonObject(o.champs.Select(c => new KeyValuePair<string, JsonNode?>(c.nom, new JsonObject { ["type"] = c.type, ["description"] = c.texte }))),
				["required"] = new JsonArray(o.champs.Where(c => c.requis).Select(c => (JsonNode)JsonValue.Create(c.nom)!).ToArray())
			}
		}).ToArray()) },
		"tools/call" => Appeler((string?)p?["name"] ?? "", p?["arguments"] as JsonObject ?? new JsonObject()),
		_ => null
	};

	private static JsonNode Appeler(string outil, JsonObject a)
	{
		try
		{
			string S(string k) { string s = ((string?)a[k] ?? throw new Exception("il manque : " + k)).Trim(); return s.IndexOfAny(new[] { '\n', '\r' }) < 0 && s.Length <= 200 ? s : throw new Exception("texte refusé : " + k); }
			string N(string k) { double d = (double?)a[k] ?? throw new Exception("il manque : " + k); return double.IsFinite(d) && Math.Abs(d) < 1e6 ? d.ToString("0.###", CultureInfo.InvariantCulture) : throw new Exception("nombre refusé : " + k); }
			string Nom(string k) => Regex.IsMatch(S(k), @"^[\p{L}\p{N}_\-]{1,40}$") ? S(k) : throw new Exception("nom refusé : " + k);
			switch (outil)
			{
				case "etat": return Texte(Jeu("info"));
				case "jouer": Jeu($"jouer {Nom("personnage")} {Nom("monde")}\nattendre 600"); return Texte(Jeu("info"));
				case "quitter_monde": return Texte(Jeu("sauver"));
				case "commande": { string c = S("texte"); return c.StartsWith('/') ? Texte(Jeu($"chat {c}\nattendre 60")) : throw new Exception("une commande commence par /"); }
				case "aller": return Texte(Jeu($"aller {N("x")} {N("y")} {N("z")}\nattendre 90\ninfo"));
				case "regarder": return Texte(Jeu($"regarder {N("lacet")} {N("tangage")}"));
				case "factions": return Texte(Jeu("factions"));
				case "photo":
					Jeu("attendre 5\ncapture mcp_photo 1280");
					return new JsonObject { ["content"] = new JsonArray(new JsonObject { ["type"] = "image", ["mimeType"] = "image/png", ["data"] = Convert.ToBase64String(File.ReadAllBytes(Path.Combine(_dossier, "mcp_photo.png"))) }) };
				case "serveur": { string o = S("ordre"); return o is "statut" or "sauvegarder" or "quitter" ? Texte(Serveur(o)) : throw new Exception("ordre inconnu"); }
				default: throw new Exception("outil inconnu : " + outil);
			}
		}
		catch (Exception e) { return new JsonObject { ["isError"] = true, ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = e.Message }) }; }
	}

	private static JsonNode Texte(string t) => new JsonObject { ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = t == "" ? "Fait." : t }) };

	private static string Fin(string f, long de)
	{
		if (!File.Exists(f)) return "";
		using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		s.Seek(Math.Min(de, s.Length), SeekOrigin.Begin);
		return new StreamReader(s, Encoding.UTF8).ReadToEnd();
	}

	private static string Envoyer(string fichier, string reponses, string ordres, Func<string, bool> fini, string absent)
	{
		if (!Directory.Exists(_dossier)) throw new Exception("Foueville n'est pas installé dans " + _dossier);
		string f = Path.Combine(_dossier, fichier), r = Path.Combine(_dossier, reponses), t = f + ".mcp";
		if (File.Exists(f)) throw new Exception(absent);
		long de = File.Exists(r) ? new FileInfo(r).Length : 0;
		File.WriteAllText(t, ordres + "\n");
		File.Move(t, f, true);
		for (int i = 0; i < 600; i++)
		{
			Thread.Sleep(100);
			string s = Fin(r, de);
			if (fini(s)) return s;
			if (i == 80 && File.Exists(f)) { File.Delete(f); throw new Exception(absent); }
		}
		throw new Exception("Pas de réponse au bout d'une minute.");
	}

	private static string Jeu(string ordres)
	{
		string s = Envoyer("ordres.txt", "resultats.txt", ordres, r => r.Contains("--- fini"), "Le jeu ne répond pas. Lance Foueville, et vérifie que le fichier banc.txt est dans son dossier Foueville.");
		return string.Join("\n", s.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 11 && !l.Contains("] > ") && !l.Contains("--- fini")).Select(l => l[11..]));
	}

	private static string Serveur(string o) => Envoyer("serveur.txt", "serveur-reponses.txt", o, r => r.Contains(o + " :"), "Aucun serveur Foueville ne tourne sur ce PC.").Trim();
}
