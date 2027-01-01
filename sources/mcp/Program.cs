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
		// Ouvert d'un double-clic (un vrai clavier au bout, pas Claude) : on installe le connecteur au lieu d'attendre en silence.
		bool main = a.Length == 0 && !Console.IsInputRedirected;
		if (main || a.Length > 0 && a[0] == "installer")
		{
			Console.WriteLine("Foueville : installation du connecteur Claude...\n");
			int code = Installer(a.Length > 1 ? a[1] : null);
			if (main)
			{
				Console.WriteLine("\nQuitte completement Claude (clic droit sur son icone pres de l'heure, Quitter), puis rouvre-le.\n\nAppuie sur Entree pour fermer.");
				Console.ReadLine();
			}
			return code;
		}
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
		("serveur", "Ordre au serveur hébergé sur ce PC : statut, sauvegarder ou quitter.", new[] { ("ordre", "string", "statut, sauvegarder ou quitter", true) }),
		("modele", "Construit un modèle dans Blockbench (ouvert, avec le plugin Pont Foueville). Le texte est une liste JSON d'ordres : {ordre:nouveau,nom} ; {ordre:os,nom,parent?,origine:[x,y,z],rotation?} ; {ordre:cubes,liste:[{nom,os,de:[x,y,z],a:[x,y,z],origine?,rotation?:[degrés],couleur?:#rrggbb,texture?,faces?:{north:{uv,texture,couleur}}}]} ; {ordre:modifier,cube,de?,a?,rotation?,origine?,couleur?} ; {ordre:supprimer,cube ou os} ; {ordre:texture,nom,image:data:image/png;base64,...} ; {ordre:etat} ; {ordre:enregistrer,nom} ; {ordre:ouvrir,nom} ; {ordre:annuler}.", new[] { ("ordres", "string", "La liste JSON", true) }),
		("modele_photo", "Photo du modèle ouvert dans Blockbench.", new[] { ("lacet", "number", "Angle autour du modèle en degrés, 35 par défaut", false), ("hauteur", "number", "Angle vers le haut en degrés, 15 par défaut", false), ("distance", "number", "60 par défaut", false), ("cible", "number", "Hauteur visée, 16 par défaut", false) })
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
				case "modele": { string l = (string?)a["ordres"] ?? throw new Exception("il manque : ordres"); if (l.Length > 8_000_000) throw new Exception("trop long"); return Texte(Blockbench(JsonNode.Parse(l) as JsonArray ?? throw new Exception("il faut une liste JSON")).ToJsonString(_lisible)); }
				case "modele_photo":
				{
					double D(string k, double d) => a[k] is { } v ? (double)v : d;
					var r = Blockbench(new JsonArray(new JsonObject { ["ordre"] = "photo", ["nom"] = "vue", ["lacet"] = D("lacet", 35), ["hauteur"] = D("hauteur", 15), ["distance"] = D("distance", 60), ["centre"] = new JsonArray(0, D("cible", 16), 0) }));
					if ((bool?)r[0]?["ok"] != true) return Texte(r.ToJsonString(_lisible));
					return new JsonObject { ["content"] = new JsonArray(new JsonObject { ["type"] = "image", ["mimeType"] = "image/png", ["data"] = Convert.ToBase64String(File.ReadAllBytes(Path.Combine(_bb, "vue.png"))) }) };
				}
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

	private static readonly System.Text.Json.JsonSerializerOptions _lisible = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
	private static readonly string _bb = Environment.GetEnvironmentVariable("FOUEVILLE_BLOCKBENCH") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Foueville", "Blockbench");

	// Parle au plugin Pont Foueville de Blockbench par deux fichiers, comme pour le jeu.
	private static JsonArray Blockbench(JsonArray ordres)
	{
		Directory.CreateDirectory(_bb);
		string f = Path.Combine(_bb, "ordre.json"), r = Path.Combine(_bb, "reponse.json"), id = Guid.NewGuid().ToString("N");
		const string absent = "Blockbench ne répond pas. Ouvre Blockbench et vérifie que le plugin Pont Foueville est actif.";
		File.WriteAllText(f + ".mcp", new JsonObject { ["id"] = id, ["ordres"] = ordres }.ToJsonString());
		File.Move(f + ".mcp", f, true);
		for (int i = 0; i < 600; i++)
		{
			Thread.Sleep(100);
			if (i == 80 && File.Exists(f)) { File.Delete(f); throw new Exception(absent); }
			if (File.Exists(f) || !File.Exists(r)) continue;
			try { var n = JsonNode.Parse(File.ReadAllText(r)); if ((string?)n?["id"] == id) return (JsonArray)n!["reponses"]!.DeepClone(); if (n?["erreur"] is { } e && File.GetLastWriteTimeUtc(r) > DateTime.UtcNow.AddSeconds(-2)) throw new Exception((string?)e); }
			catch (Exception e) when (e is IOException or System.Text.Json.JsonException) { }
		}
		throw new Exception(absent);
	}

	private static string Jeu(string ordres)
	{
		string s = Envoyer("ordres.txt", "resultats.txt", ordres, r => r.Contains("--- fini"), "Le jeu ne répond pas. Lance Foueville, et vérifie que le fichier banc.txt est dans son dossier Foueville.");
		return string.Join("\n", s.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 11 && !l.Contains("] > ") && !l.Contains("--- fini")).Select(l => l[11..]));
	}

	private static string Serveur(string o) => Envoyer("serveur.txt", "serveur-reponses.txt", o, r => r.Contains(o + " :"), "Aucun serveur Foueville ne tourne sur ce PC.").Trim();

	// Ajoute le connecteur dans la configuration de Claude pour Windows, sans toucher aux autres connecteurs. Une copie de l'ancien fichier est gardée.
	private static int Installer(string? test)
	{
		string moi = Environment.ProcessPath!, dll = Path.Combine(AppContext.BaseDirectory, "FouevilleMCP.dll");
		bool parDotnet = Path.GetFileNameWithoutExtension(moi).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
		string? jeu = Path.GetDirectoryName(parDotnet ? dll : moi);
		while (jeu != null && !string.Equals(Path.GetFileName(jeu), "FouevilleJeu", StringComparison.OrdinalIgnoreCase)) jeu = Path.GetDirectoryName(jeu);
		jeu ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "Terraria", "tModLoader", "FouevilleJeu");
		var journal = new List<string>();
		void Dire(string t) { Console.WriteLine(t); journal.Add(t); }
		var dossiers = new List<string>();
		if (test != null) dossiers.Add(test);
		else
		{
			dossiers.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Claude"));
			string paquets = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
			if (Directory.Exists(paquets))
				foreach (string d in Directory.GetDirectories(paquets, "Claude_*"))
					dossiers.Add(Path.Combine(d, "LocalCache", "Roaming", "Claude"));
		}
		int faits = 0;
		foreach (string d in dossiers.Where(Directory.Exists))
		{
			string f = Path.Combine(d, "claude_desktop_config.json");
			try
			{
				string ancien = File.Exists(f) ? File.ReadAllText(f) : "";
				JsonObject c = string.IsNullOrWhiteSpace(ancien) ? new JsonObject() : JsonNode.Parse(ancien) as JsonObject ?? throw new Exception("contenu inattendu");
				if (c["mcpServers"] is not JsonObject s) c["mcpServers"] = s = new JsonObject();
				s["foueville"] = new JsonObject { ["command"] = moi, ["args"] = parDotnet ? new JsonArray(dll, jeu) : new JsonArray(jeu) };
				if (ancien != "") File.WriteAllText(f + ".avant-foueville", ancien);
				string t = f + ".tmp";
				File.WriteAllText(t, c.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
				File.Move(t, f, true);
				Dire("OK : connecteur Foueville ajoute dans " + f);
				faits++;
			}
			catch (Exception e) { Dire("ECHEC : " + f + " -> " + e.Message + " (fichier laisse tel quel)"); }
		}
		if (faits == 0) Dire("Claude pour Windows n'a pas ete trouve sur ce PC.");
		try { File.WriteAllLines(Path.Combine(jeu, "connecteur.txt"), journal); } catch (Exception) { }
		return faits > 0 ? 0 : 1;
	}
}
