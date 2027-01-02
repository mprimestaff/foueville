using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace FouevilleLauncher
{
	public class Serveur { public string nom { get; set; } = "Foueville"; public string adresse { get; set; } = ""; public int port { get; set; } = 7777; }
	public class Nouvelle { public string titre { get; set; } = ""; public string texte { get; set; } = ""; }
	public class ModInfo
	{
		public string nom { get; set; } = ""; public string titre { get; set; } = ""; public string texte { get; set; } = "";
		public bool requis { get; set; } public bool joueur { get; set; }
		public string atelier { get; set; } = ""; public string version { get; set; } = ""; public string url { get; set; } = ""; public string sha256 { get; set; } = "";
	}
	public class MajInfo { public string version { get; set; } = ""; public string url { get; set; } = ""; public string sha256 { get; set; } = ""; }
	public class Liste
	{
		public string version { get; set; } = ""; public string jeu { get; set; } = "";
		public MajInfo launcher { get; set; } = new(); public MajInfo trailer { get; set; } = new(); public Serveur serveur { get; set; } = new(); public List<ModInfo> mods { get; set; } = new(); public List<Nouvelle> nouvelles { get; set; } = new();
	}
	public class Options { public string derniereMaj { get; set; } = ""; public bool trailerVu { get; set; } public bool intro { get; set; } = true; public bool sonIntro { get; set; } = true; public string depot { get; set; } = ""; public string tmodloader { get; set; } = ""; public string pseudo { get; set; } = ""; public List<string> coupes { get; set; } = new(); }

	// Tout ce que fait le launcher, sans l'affichage : il range Foueville dans son propre dossier et ne touche pas au Terraria normal.
	public class Noyau
	{
		public readonly string Base, Instance;
		public Liste Liste = new();
		public Options Options = new();
		public string Jeu;
		public bool EnLigne;
		private static readonly HttpClient Web = new() { Timeout = TimeSpan.FromSeconds(15) };

		public Noyau(string dossierBase = null, string jeu = null)
		{
			Base = dossierBase ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "Terraria", "tModLoader");
			Instance = Path.Combine(Base, "FouevilleJeu");
			Directory.CreateDirectory(Path.Combine(Instance, "Mods"));
			_journal = Path.Combine(Instance, "launcher-journal.txt");
			try { File.WriteAllText(_journal, $"Launcher {VersionLauncher}\n"); } catch (Exception) { }
			try { if (File.Exists(FichierOptions)) Options = JsonSerializer.Deserialize<Options>(File.ReadAllText(FichierOptions)) ?? new(); } catch (JsonException) { }
			Jeu = jeu ?? TrouverJeu();
			Lire(Encoding.UTF8.GetString(Ressource("foueville.json")));
			try { if (File.Exists(Copie)) Lire(File.ReadAllText(Copie), true); } catch (Exception) { }
		}

		private string FichierOptions => Path.Combine(Instance, "launcher.json");
		private string Copie => Path.Combine(Instance, "foueville.json");
		public string Mods => Path.Combine(Instance, "Mods");
		public void Garder() => File.WriteAllText(FichierOptions, JsonSerializer.Serialize(Options));

		// Petit journal pour le dépannage ; il repart de zéro à chaque ouverture.
		private static string _journal;
		public static void Noter(string t) { try { if (_journal != null) File.AppendAllText(_journal, $"[{DateTime.Now:HH:mm:ss}] {t}\n"); } catch (Exception) { } }

		public static byte[] Ressource(string nom)
		{
			using Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(nom) ?? throw new FileNotFoundException(nom);
			using var m = new MemoryStream();
			s.CopyTo(m);
			return m.ToArray();
		}

		private void Lire(string json, bool plusRecente = false)
		{
			Liste l = JsonSerializer.Deserialize<Liste>(json) ?? throw new JsonException();
			// Un nom de mod devient un nom de fichier : on n'accepte que des lettres et des chiffres.
			l.mods.RemoveAll(m => !Regex.IsMatch(m.nom, "^[A-Za-z0-9_]{1,60}$"));
			if (l.mods.Count == 0 || !l.mods.Any(m => m.nom == "Foueville"))
				throw new JsonException("liste de mods vide");
			if (!plusRecente || Comparer(l.version, Liste.version) >= 0)
				Liste = l;
		}

		public static int Comparer(string a, string b) => Version.TryParse(a, out Version x) && Version.TryParse(b, out Version y) ? x.CompareTo(y) : string.CompareOrdinal(a, b);

		// ---- Le jeu ----

		public string TrouverJeu()
		{
			if (Bon(Options.tmodloader))
				return Options.tmodloader;
			var steam = new List<string>();
			if (OperatingSystem.IsWindows())
			{
				if (Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is string s) steam.Add(s.Replace('/', '\\'));
				steam.Add(@"C:\Program Files (x86)\Steam");
			}
			foreach (string s in steam.ToArray())
				steam.AddRange(Bibliotheques(Path.Combine(s, "steamapps", "libraryfolders.vdf")));
			return steam.Select(s => Path.Combine(s, "steamapps", "common", "tModLoader")).FirstOrDefault(Bon);
		}

		public static bool Bon(string d) => !string.IsNullOrEmpty(d) && File.Exists(Path.Combine(d, "tModLoader.dll")) && File.Exists(Path.Combine(d, "start-tModLoader.bat"));

		public static IEnumerable<string> Bibliotheques(string vdf)
		{
			if (!File.Exists(vdf)) return Array.Empty<string>();
			return Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\"").Select(m => m.Groups[1].Value.Replace("\\\\", "\\")).ToList();
		}

		// ---- Mods ----

		public enum Etat { Pret, Manque, AMettreAJour }

		public string OuEst(ModInfo m)
		{
			string ici = Path.Combine(Mods, m.nom + ".tmod");
			if (File.Exists(ici)) return ici;
			if (Jeu != null && Regex.IsMatch(m.atelier, "^[0-9]+$"))
			{
				string a = Path.GetFullPath(Path.Combine(Jeu, "..", "..", "workshop", "content", "1281930", m.atelier));
				if (Directory.Exists(a))
					return Directory.EnumerateFiles(a, m.nom + ".tmod", SearchOption.AllDirectories).OrderByDescending(f => f).FirstOrDefault();
			}
			return null;
		}

		public Etat EtatDe(ModInfo m)
		{
			string f = OuEst(m);
			if (f == null) return Etat.Manque;
			return m.sha256 != "" && !m.joueur && Comparer(VersionDe(f), m.version) < 0 ? Etat.AMettreAJour : Etat.Pret;
		}

		public bool Actif(ModInfo m) => m.requis || !Options.coupes.Contains(m.nom);
		public IEnumerable<ModInfo> Manquants => Liste.mods.Where(m => m.requis && m.joueur && EtatDe(m) == Etat.Manque);
		public bool Pret => Jeu != null && !Manquants.Any();

		// En-tête d'un .tmod : « TMOD », version du jeu, empreinte, signature, taille, nom, version.
		public static (string nom, string version) Entete(string fichier)
		{
			using var r = new BinaryReader(File.OpenRead(fichier));
			if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "TMOD") throw new InvalidDataException("Ce fichier n'est pas un mod tModLoader.");
			r.ReadString();
			r.ReadBytes(20 + 256 + 4);
			return (r.ReadString(), r.ReadString());
		}

		private static string VersionDe(string f) { try { return Entete(f).version; } catch (Exception) { return "0"; } }

		// Le joueur dépose un mod : on regarde son vrai nom, pas celui du fichier.
		public ModInfo Deposer(string fichier)
		{
			var (nom, version) = Entete(fichier);
			ModInfo m = Liste.mods.FirstOrDefault(x => x.nom == nom) ?? throw new InvalidDataException($"« {nom} » ne fait pas partie de Foueville.");
			if (!m.joueur) throw new InvalidDataException("Ce mod est déjà fourni par le launcher.");
			string but = Path.Combine(Mods, nom + ".tmod");
			if (Path.GetFullPath(fichier) != Path.GetFullPath(but))
				File.Copy(fichier, but, true);
			Options.coupes.Remove(nom);
			Garder();
			return m;
		}

		public async Task Chercher()
		{
			string d = Options.depot != "" ? Options.depot : Encoding.UTF8.GetString(Ressource("depot.txt")).Trim();
			if (d == "") return;
			if (!Uri.TryCreate(d, UriKind.Absolute, out Uri u) || u.Scheme != "https") throw new InvalidDataException("L'adresse de la liste doit commencer par https.");
			string j = await Web.GetStringAsync(u);
			Lire(j);
			File.WriteAllText(Copie, j);
			EnLigne = true;
		}

		public async Task Preparer(Action<string> dire)
		{
			dire("Vérification des fichiers...");
			if (!File.Exists(Path.Combine(Instance, "config.json"))) File.WriteAllBytes(Path.Combine(Instance, "config.json"), Ressource("config.json"));
			if (!File.Exists(FichierTouches)) File.WriteAllBytes(FichierTouches, Ressource("touches.json"));
			foreach (ModInfo m in Liste.mods.Where(m => !m.joueur))
			{
				string but = Path.Combine(Mods, m.nom + ".tmod");
				if (File.Exists(but) && (m.sha256 == "" || Empreinte(File.ReadAllBytes(but)) == m.sha256.ToLowerInvariant())) continue; // exactement la version du serveur
				byte[] d = null;
				if (m.nom == "Foueville" && Empreinte(Ressource("Foueville.tmod")) == m.sha256.ToLowerInvariant()) d = Ressource("Foueville.tmod");
				else if (Uri.TryCreate(m.url, UriKind.Absolute, out Uri u) && u.Scheme == "https")
				{
					dire($"Téléchargement de {m.titre} {m.version}...");
					string quoi = $"Téléchargement de {m.titre} {m.version}";
					using var mem = new MemoryStream();
					await Telecharger(u, mem, p => dire($"{quoi} : {p} %"));
					d = mem.ToArray();
				}
				if (d == null) throw new InvalidDataException($"{m.titre} {m.version} n'est pas disponible.");
				if (Empreinte(d) != m.sha256.ToLowerInvariant()) throw new InvalidDataException($"{m.titre} : le fichier reçu n'est pas le bon. Rien n'a été installé.");
				string t = but + ".tmp";
				File.WriteAllBytes(t, d);
				try { File.Move(t, but, true); }
				catch (IOException) { File.Delete(t); throw new IOException("Ferme Foueville avant de le mettre à jour."); }
			}
			// Un mod ajouté par le joueur et pris dans l'atelier Steam : on en garde une copie ici.
			foreach (ModInfo m in Liste.mods.Where(m => m.joueur && Actif(m)))
				if (OuEst(m) is { } la && Path.GetFullPath(Path.GetDirectoryName(la)) != Path.GetFullPath(Mods)) File.Copy(la, Path.Combine(Mods, m.nom + ".tmod"), true);
			var actifs = Liste.mods.Where(m => Actif(m) && OuEst(m) != null).Select(m => m.nom).ToList();
			File.WriteAllText(Path.Combine(Mods, "enabled.json"), JsonSerializer.Serialize(actifs));
		}

		// ---- Le trailer, montré une fois avant la première partie ----

		public string FichierTrailer => Path.Combine(Instance, "trailer.mp4");
		public bool TrailerPret { get; private set; }
		private Task _trailer;
		public Task ChercherTrailer() => _trailer == null || _trailer.IsCompleted && !TrailerPret ? _trailer = Trailer() : _trailer;
		private async Task Trailer()
		{
			string sha = Liste.trailer.sha256.ToLowerInvariant();
			if (TrailerPret || sha == "" || !Uri.TryCreate(Liste.trailer.url, UriKind.Absolute, out Uri u) || u.Scheme != "https") return;
			try
			{
				bool Bonne(string f) { using var s = File.OpenRead(f); return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant() == sha; }
				if (File.Exists(FichierTrailer) && await Task.Run(() => Bonne(FichierTrailer))) { TrailerPret = true; return; }
				string t = FichierTrailer + ".tmp";
				await using (var f = File.Create(t)) await Telecharger(u, f, _ => { });
				if (!await Task.Run(() => Bonne(t))) { File.Delete(t); Noter("trailer : mauvaise empreinte"); return; }
				File.Move(t, FichierTrailer, true);
				TrailerPret = true;
			}
			catch (Exception e) { Noter("trailer : " + e.Message); }
		}

		// Le délai porte sur chaque morceau, pas sur le total : une connexion lente finit quand même.
		private static readonly HttpClient Lourd = new() { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
		public static async Task Telecharger(Uri u, Stream vers, Action<int> part)
		{
			using var stop = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(30));
			try
			{
				using HttpResponseMessage r = await Lourd.GetAsync(u, HttpCompletionOption.ResponseHeadersRead, stop.Token);
				r.EnsureSuccessStatusCode();
				long total = r.Content.Headers.ContentLength ?? 0, fait = 0;
				await using Stream s = await r.Content.ReadAsStreamAsync(stop.Token);
				var b = new byte[1 << 16];
				int n, vu = -1;
				while ((n = await s.ReadAsync(b, stop.Token)) > 0)
				{
					await vers.WriteAsync(b.AsMemory(0, n), stop.Token);
					stop.CancelAfter(TimeSpan.FromSeconds(30));
					fait += n;
					int p = total > 0 ? (int)(fait * 100 / total) : 0;
					if (p != vu) part(vu = p);
				}
			}
			catch (OperationCanceledException) { throw new IOException("La connexion est trop lente ou coupée. Réessaie."); }
		}

		// ---- Le launcher se met à jour lui-même ----

		public static string VersionLauncher => Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
		public bool LauncherAJour => Liste.launcher.version == "" || Comparer(VersionLauncher, Liste.launcher.version) >= 0
			// Garde-fou : la même mise à jour n'est jamais installée deux fois de suite.
			|| Options.derniereMaj == Liste.launcher.sha256.ToLowerInvariant();

		// Télécharge le nouveau launcher à côté de l'ancien, vérifie son empreinte, puis échange les deux.
		// Windows laisse renommer un programme ouvert : la nouvelle version sert dès le prochain lancement.
		public async Task<bool> MajLauncher(string exe, Action<int> part)
		{
			if (LauncherAJour || string.IsNullOrEmpty(exe) || !File.Exists(exe)) return false;
			if (!Uri.TryCreate(Liste.launcher.url, UriKind.Absolute, out Uri u) || u.Scheme != "https") return false;
			string sha = Liste.launcher.sha256.ToLowerInvariant(), neuf = exe + ".nouveau";
			try
			{
				await using (var f = File.Create(neuf)) await Telecharger(u, f, part);
				return Echanger(exe, neuf, sha);
			}
			finally { try { File.Delete(neuf); } catch (Exception) { } }
		}

		public bool Echanger(string exe, string neuf, string sha)
		{
			using (var f = File.OpenRead(neuf))
			{
				if (Convert.ToHexString(SHA256.HashData(f)).ToLowerInvariant() != sha) throw new InvalidDataException("Le launcher reçu n'est pas le bon. Rien n'a été changé.");
				f.Position = 0;
				if (f.ReadByte() != 'M' || f.ReadByte() != 'Z') throw new InvalidDataException("Le launcher reçu n'est pas un programme. Rien n'a été changé.");
			}
			string vieux = exe + ".ancien";
			File.Move(exe, vieux, true);
			try { File.Move(neuf, exe); }
			catch (Exception) { File.Move(vieux, exe, true); throw; }
			Options.derniereMaj = sha;
			Garder();
			return true;
		}

		// Le launcher s'appelait Foueville.exe. Il se copie sous son nouveau nom, ouvre la copie et se ferme ; la copie enlève l'ancien.
		// On ne renomme pas le fichier ouvert : le programme y lit encore ses propres morceaux et planterait.
		public const string AncienNom = "Foueville.exe", Nom = "MiniCorpLauncher.exe";
		public static bool Renommer(string exe, string[] a)
		{
			if (string.IsNullOrEmpty(exe) || !Path.GetFileName(exe).Equals(AncienNom, StringComparison.OrdinalIgnoreCase)) return false;
			string neuf = Path.Combine(Path.GetDirectoryName(exe), Nom), essai = neuf + ".copie";
			if (File.Exists(neuf)) return false;
			try
			{
				File.Copy(exe, essai, true);
				File.Move(essai, neuf);
				Process.Start(new ProcessStartInfo(neuf, a.Contains("--maj") ? "--maj --renomme" : "--renomme") { UseShellExecute = false });
				return true;
			}
			catch (Exception)
			{
				foreach (string f in new[] { essai, neuf }) try { File.Delete(f); } catch (Exception) { }
				return false;
			}
		}

		public static async Task Balayer(string exe)
		{
			var restes = new List<string> { exe + ".ancien" };
			if (Path.GetFileName(exe) == Nom)
			{
				string vieux = Path.Combine(Path.GetDirectoryName(exe), AncienNom);
				restes.Add(vieux + ".ancien");
				if (Environment.GetCommandLineArgs().Contains("--renomme")) restes.Add(vieux);
			}
			for (int i = 0; i < 10 && restes.Any(File.Exists); i++)
			{
				foreach (string f in restes) try { File.Delete(f); } catch (Exception) { }
				await Task.Delay(1000);
			}
		}

		public static string Empreinte(byte[] d) => Convert.ToHexString(SHA256.HashData(d)).ToLowerInvariant();
		private string FichierTouches => Path.Combine(Instance, "input profiles.json");
		public void RemettreTouches() => File.WriteAllBytes(FichierTouches, Ressource("touches.json"));

		// ---- Lancer ----

		public ProcessStartInfo Commande(bool serveur)
		{
			var i = new ProcessStartInfo("cmd.exe") { WorkingDirectory = Jeu, UseShellExecute = false, CreateNoWindow = true };
			// Steam met les mods à jour tout seul, et tModLoader prend toujours le plus récent : un 3D Terraria plus neuf que celui du serveur empêche Foueville de se charger.
			// On lui montre donc un atelier vide : seuls les mods du dossier de Foueville comptent.
			string vide = Path.Combine(Instance, "SansAtelier");
			Directory.CreateDirectory(vide);
			string a = $"/c start-tModLoader.bat -tmlsavedirectory \"{Instance}\" -steamworkshopfolder \"{vide}\"";
			if (serveur && !Regex.IsMatch(Liste.serveur.adresse, @"^[A-Za-z0-9.\-]{1,253}$")) throw new InvalidDataException("L'adresse du serveur n'est pas valide.");
			i.Arguments = a;
			return i;
		}

		// Le mod lit ce fichier au démarrage : il entre directement, sans passer par les menus de Terraria.
		public void Demander(bool serveur)
		{
			string d = Path.Combine(Instance, "Foueville"), f = Path.Combine(d, "depart.json");
			Directory.CreateDirectory(d);
			File.WriteAllText(f + ".tmp", JsonSerializer.Serialize(new { pseudo = Options.pseudo, action = serveur ? "rejoindre" : "solo", adresse = serveur ? Liste.serveur.adresse : "", port = Liste.serveur.port }));
			File.Move(f + ".tmp", f, true);
		}

		public static string PseudoValide(string p) => Regex.Replace(p ?? "", @"[^\p{L}\p{N} _\-]", "").Trim() is { } t && t.Length > 20 ? t[..20].Trim() : Regex.Replace(p ?? "", @"[^\p{L}\p{N} _\-]", "").Trim();

		// Le dernier personnage joué, pour ne pas redemander le pseudo à quelqu'un qui en a déjà un.
		public string DernierPerso()
		{
			string d = Path.Combine(Instance, "Players");
			return Directory.Exists(d) ? Directory.GetFiles(d, "*.plr").OrderByDescending(File.GetLastWriteTime).Select(Path.GetFileNameWithoutExtension).FirstOrDefault() ?? "" : "";
		}

		public string FichierSkin => Path.Combine(Instance, "Foueville", "skins", Options.pseudo + ".png");

		// Garde un skin Minecraft pour ce pseudo. Le jeu le prend au démarrage. On lit la taille dans l'en-tête de l'image.
		public void PoserSkin(string f)
		{
			if (Options.pseudo.Length < 2) throw new InvalidDataException("Choisis d'abord ton pseudo.");
			var i = new FileInfo(f);
			if (i.Length is < 60 or > 400_000) throw new InvalidDataException("Cette image n'est pas un skin Minecraft.");
			byte[] b = File.ReadAllBytes(f);
			int L(int o) => b[o] << 24 | b[o + 1] << 16 | b[o + 2] << 8 | b[o + 3];
			if (b[0] != 0x89 || b[1] != 'P' || b[2] != 'N' || b[3] != 'G' || L(16) != 64 || L(20) is not (32 or 64)) throw new InvalidDataException("Ce n'est pas un skin Minecraft : il faut une image de 64 sur 64.");
			Directory.CreateDirectory(Path.GetDirectoryName(FichierSkin));
			File.WriteAllBytes(FichierSkin, b);
		}

		public List<string> Mondes() => Directory.Exists(Path.Combine(Instance, "Worlds")) ? Directory.GetFiles(Path.Combine(Instance, "Worlds"), "*.wld").OrderByDescending(File.GetLastWriteTime).ToList() : new();

		public ProcessStartInfo CommandeServeur(string monde, int port, int joueurs)
		{
			string dotnet = Path.Combine(Jeu, "dotnet", "dotnet.exe");
			var i = new ProcessStartInfo(File.Exists(dotnet) ? dotnet : "dotnet") { WorkingDirectory = Jeu, UseShellExecute = false };
			foreach (string a in new[] { "tModLoader.dll", "-server", "-tmlsavedirectory", Instance, "-world", monde, "-port", port.ToString(), "-players", joueurs.ToString(), "-noupnp" }) i.ArgumentList.Add(a);
			return i;
		}

		public void Ordonner(string c)
		{
			string d = Path.Combine(Instance, "Foueville");
			Directory.CreateDirectory(d);
			File.WriteAllText(Path.Combine(d, "_serveur.tmp"), c);
			File.Move(Path.Combine(d, "_serveur.tmp"), Path.Combine(d, "serveur.txt"), true);
		}

		public static async Task<bool> Repond(string hote, int port)
		{
			if (string.IsNullOrEmpty(hote)) return false;
			try
			{
				using var c = new TcpClient();
				Task t = c.ConnectAsync(hote, port);
				return await Task.WhenAny(t, Task.Delay(2500)) == t && c.Connected;
			}
			catch (Exception) { return false; }
		}
	}
}
