using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameInput;
using Terraria.ModLoader;

namespace Foueville
{
	// Suit la disposition du clavier de Windows : avancer reste sous les mêmes doigts en AZERTY, QWERTY, QWERTZ et les autres.
	// Une touche que le joueur a changée lui-même n'est jamais remplacée.
	public class Clavier : ModSystem
	{
		private class Memoire { public string plan { get; set; } = ""; public string choix { get; set; } = ""; public Dictionary<string, string> posees { get; set; } = new(); }

		// Ces commandes tiennent à une place sur le clavier (nommée comme sur un QWERTY), les autres à la lettre écrite dessus.
		private static readonly Dictionary<string, Keys> Places = new() { ["Up"] = Keys.W, ["Left"] = Keys.A, ["Down"] = Keys.S, ["Right"] = Keys.D, ["Throw"] = Keys.Q };
		private static readonly Dictionary<string, Keys> Lettres = new()
		{
			["Inventory"] = Keys.E, ["Grapple"] = Keys.F, ["QuickMount"] = Keys.R, ["QuickHeal"] = Keys.H, ["QuickMana"] = Keys.K, ["QuickBuff"] = Keys.B, ["MapFull"] = Keys.M,
			["TerraVoxel/HammerShape"] = Keys.V, ["TerraVoxel/OpenSettings"] = Keys.O, ["TerraVoxel/FlipGravity"] = Keys.C,
			["Foueville/OuvrirChat"] = Keys.T, ["Foueville/AccepterTpa"] = Keys.Y, ["Foueville/RefuserTpa"] = Keys.N, ["Foueville/MenuFactions"] = Keys.G, ["Foueville/CarteFoueville"] = Keys.J
		};
		private static readonly Dictionary<string, string[]> Usine = new() { ["Up"] = new[] { "Z", "W" }, ["Left"] = new[] { "Q", "A" }, ["Down"] = new[] { "S" }, ["Right"] = new[] { "D" }, ["Throw"] = new[] { "A", "Q", "T" } };

		private static Memoire _m;
		private static int _attente;
		private static string _annonce;
		public static string Nom { get; private set; } = "";
		public static Func<Keys, Keys> Essai; // le banc d'essai imite un autre clavier

		private static string Fichier => Path.Combine(Main.SavePath, "Foueville", "clavier.json");

		public override void Load() { if (!Main.dedServ) Main.OnPostDraw += Tic; }
		public override void Unload() { Main.OnPostDraw -= Tic; Essai = null; _m = null; }

		private static void Tic(GameTime _)
		{
			if (_annonce != null && Jeu.Pret) { Jeu.Dire(_annonce, Jeu.Or); _annonce = null; }
			if (--_attente > 0 || PlayerInput.CurrentProfile == null || !string.IsNullOrEmpty(PlayerInput.ListeningTrigger)) return;
			_attente = 60;
			if (Reglages.Moi == null || !Reglages.Moi.ClavierAuto && !_force) return;
			try { Suivre(); }
			catch (Exception e) { _attente = int.MaxValue; ModContent.GetInstance<Foueville>().Logger.Warn("Clavier : " + e); }
		}

		// Touche portée par une place du clavier, dans la disposition du moment.
		private static Keys Ici(Keys place)
		{
			Keys k = Essai != null ? Essai(place) : Keyboard.GetKeyFromScancodeEXT(place);
			return k == Keys.None ? place : k;
		}

		// Les touches de déplacement : la place sur le clavier, ou ce que le joueur a choisi dans le menu.
		private static Keys Pas(Keys place) => _m?.choix switch
		{
			"WASD" => place,
			"ZQSD" => place switch { Keys.W => Keys.Z, Keys.A => Keys.Q, Keys.Q => Keys.A, _ => place },
			_ => Ici(place)
		};

		public static string Choix => _m?.choix ?? "";
		private static bool _force;
		public static void Choisir(string choix)
		{
			_m ??= new Memoire();
			(_m.choix, _m.plan, _force, _attente) = (choix, "", true, 0);
		}

		// Le moteur ignore les lettres qu'il ne connaît pas (é, ù, cyrillique...). On leur donne le nom de leur place, sinon la touche est morte.
		private static MethodInfo _lire;
		private static IDictionary _codes, _places;
		private static void Completer()
		{
			if (_lire == null)
			{
				Assembly fna = typeof(Keyboard).Assembly;
				Type p = fna.GetType("Microsoft.Xna.Framework.SDL2_FNAPlatform", true);
				_codes = (IDictionary)p.GetField("INTERNAL_keyMap", Jeu.Tout).GetValue(null);
				_places = (IDictionary)p.GetField("INTERNAL_xnaMap", Jeu.Tout).GetValue(null);
				_lire = fna.GetType("SDL2.SDL", true).GetMethod("SDL_GetKeyFromScancode", Jeu.Tout);
			}
			foreach (DictionaryEntry e in _places)
			{
				int code = Convert.ToInt32(_lire.Invoke(null, new[] { e.Value }));
				if (code != 0 && !_codes.Contains(code)) _codes[code] = (Keys)(int)e.Key;
			}
		}

		private static void Suivre()
		{
			if (Essai == null) Completer();
			if (_m == null)
			{
				_m = new Memoire();
				try { if (File.Exists(Fichier)) _m = JsonSerializer.Deserialize<Memoire>(File.ReadAllText(Fichier)) ?? _m; } catch (Exception) { }
				_m.posees ??= new();
			}
			string plan = string.Concat(Enumerable.Range((int)Keys.A, 26).Select(k => (int)Ici((Keys)k) + " "));
			Nom = (Ici(Keys.Q), Ici(Keys.W), Ici(Keys.Y)) switch
			{
				(Keys.A, Keys.Z, Keys.Y) => "AZERTY",
				(Keys.Q, Keys.W, Keys.Y) when Ici(Keys.S) == Keys.S => "QWERTY",
				(Keys.Q, Keys.W, Keys.Z) => "QWERTZ",
				_ => "détecté"
			};
			var jeu = PlayerInput.CurrentProfile.InputModes[InputMode.Keyboard].KeyStatus;
			var menus = PlayerInput.CurrentProfile.InputModes[InputMode.KeyboardUI].KeyStatus;
			bool remis = Remis(jeu, "Z", "Q", "A") && Pas(Keys.W) != Keys.Z || Remis(jeu, "W", "A", "T");
			bool neuves = Naitre(jeu);
			if (plan == _m.plan && !remis)
			{
				if (neuves) Garder();
				return;
			}

			// Sur un clavier où les lettres courantes ont bougé (Dvorak, Bépo), tout suit la place : sinon deux commandes tomberaient sur la même touche.
			bool parLettre = new[] { Keys.E, Keys.R, Keys.T, Keys.F, Keys.G, Keys.H, Keys.J, Keys.K, Keys.B, Keys.N, Keys.V, Keys.C, Keys.O }.All(k => Ici(k) == k);
			bool change = false;
			foreach (var (nom, place) in Places)
			{
				change |= Poser(jeu, nom, nom, Pas(place).ToString(), Usine[nom], remis);
				if (nom != "Throw") Poser(menus, nom, "menus/" + nom, Pas(place).ToString(), Usine[nom], remis);
			}
			foreach (var (nom, lettre) in Lettres)
				change |= Poser(jeu, nom, nom, (parLettre ? lettre : Ici(lettre)).ToString(), new[] { lettre.ToString() }, false);
			_m.plan = plan;
			_force = false;
			Garder();
			if (change) _annonce = $"Clavier {Nom} : {Avancer} pour avancer. Ça ne va pas ? Menu {Touche("Foueville/MenuJeu")}, onglet Aide.";
		}

		private static void Garder()
		{
			Directory.CreateDirectory(Path.GetDirectoryName(Fichier));
			File.WriteAllText(Fichier, JsonSerializer.Serialize(_m));
			PlayerInput.Save();
		}

		// Terraria laisse vide une commande ajoutée après coup au mod. On lui donne sa touche une seule fois : le joueur peut la vider ensuite.
		private static bool Naitre(Dictionary<string, List<string>> t)
		{
			bool une = false;
			foreach (var (nom, touche) in Lettres.Where(x => x.Key.StartsWith("Foueville/")).Select(x => (x.Key, x.Value)).Append(("Foueville/EcranF3", Keys.F3)).Append(("Foueville/MenuAdmin", Keys.F4)).Append(("Foueville/Zoom", Keys.X)).Append(("Foueville/MenuJeu", Keys.P)).Append(("Foueville/ListeJoueurs", Keys.Tab)))
			{
				if (_m.posees.ContainsKey(nom) || !t.TryGetValue(nom, out var l)) continue;
				if (l.Count == 0) l.Add(touche.ToString());
				_m.posees[nom] = l.Contains(touche.ToString()) ? touche.ToString() : "";
				une = true;
			}
			return une;
		}

		// Touches de déplacement remises d'origine, par le launcher ou par les options de Terraria.
		private static bool Remis(Dictionary<string, List<string>> t, string haut, string gauche, string jeter) =>
			Seule(t, "Up") == haut && Seule(t, "Left") == gauche && Seule(t, "Throw") == jeter;
		private static string Seule(Dictionary<string, List<string>> t, string nom) => t.TryGetValue(nom, out var l) && l.Count == 1 ? l[0] : "";

		private static bool Poser(Dictionary<string, List<string>> t, string nom, string cle, string voulue, string[] usine, bool remis)
		{
			if (!t.TryGetValue(nom, out var l)) return false;
			bool connue = _m.posees.TryGetValue(cle, out string avant) && !remis;
			int i = connue ? l.IndexOf(avant) : l.FindIndex(usine.Contains);
			if (i < 0 && _force && Places.ContainsKey(nom)) { l.Insert(0, voulue); _m.posees[cle] = voulue; return true; }
			if (i < 0) { _m.posees[cle] = ""; return false; } // choisie par le joueur
			_m.posees[cle] = voulue;
			if (l[i] == voulue) return false;
			l[i] = voulue;
			return true;
		}

		// Nom de la touche d'une commande, pour les aides à l'écran.
		public static string Touche(string nom)
		{
			if (PlayerInput.CurrentProfile == null || !PlayerInput.CurrentProfile.InputModes[InputMode.Keyboard].KeyStatus.TryGetValue(nom, out var l) || l.Count == 0) return "?";
			return l[0] switch { "OemComma" => ",", "OemPeriod" => ".", "OemQuotes" => "'", "OemSemicolon" => ";", "Space" => "Espace", "CapsLock" => "Verr Maj", var k => k };
		}
		public static string Avancer
		{
			get { string s = Touche("Up") + Touche("Left") + Touche("Down") + Touche("Right"); return s.Length == 4 ? s : string.Join(" ", new[] { "Up", "Left", "Down", "Right" }.Select(Touche)); }
		}
		public static string Etat() => $"clavier={Nom} avancer={Avancer} " + string.Join(" ", new[] { "Throw" }.Concat(Lettres.Keys).Append("Foueville/MenuAdmin").Select(k => k + "=" + Touche(k))) + " menus=" + string.Join("|", new[] { "Up", "Left", "Down", "Right" }.Select(k => string.Join("+", PlayerInput.CurrentProfile.InputModes[InputMode.KeyboardUI].KeyStatus[k])));
		public static void Relire() => _attente = 0;
	}
}
