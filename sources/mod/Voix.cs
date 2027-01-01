using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Concentus.Enums;
using Concentus.Structs;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace Foueville
{
	// Le chat vocal de proximité : on s'entend selon la distance et la direction, sans autre logiciel.
	// Le micro n'est ouvert que pendant qu'on tient la touche, sauf si le joueur choisit le mode continu.
	public class Voix : ModSystem
	{
		public const int Freq = 48000, Trame = 960, Paquet = 3; // trames de 20 ms, envoyées par trois. Ne pas passer à 24 000 : Concentus y décode du silence.
		public const float Portee = 48f, Proche = 4f;
		private static readonly Color Pale = new(211, 218, 255), Bleu = new(43, 55, 120), Vert = new(44, 122, 60), Rouge = new(150, 48, 52), Cyan = new(55, 213, 252), Rose = new(226, 84, 251);

		private static ModKeybind _touche, _equipe;
		private static bool _panne;
		public static string Souci = "";

		public override void Load()
		{
			_touche = KeybindLoader.RegisterKeybind(Mod, "Parler", "CapsLock");
			_equipe = KeybindLoader.RegisterKeybind(Mod, "ParlerFaction", "U");
		}
		public override void Unload() { _touche = _equipe = null; if (!Main.dedServ) Tout(false); }
		public override void OnWorldUnload() { if (!Main.dedServ) Tout(false); }
		public override void ClearWorld() { Array.Clear(_jeton); Array.Clear(_quand); }

		private static void Tout(bool _) { Fermer(); foreach (Ami a in _amis.Values) a.Jeter(); _amis.Clear(); _echo = false; }

		// ---- Micro ----

		private static Microphone _micro;
		private static OpusEncoder _codeur;
		private static readonly byte[] _lu = new byte[44100 * 2];
		private static readonly Convertisseur _conv = new();
		private static readonly List<short> _file = new();
		private static readonly List<byte[]> _trames = new();
		private static ushort _suite;
		private static int _reste;
		private static float _niveau;
		private static bool _echo;
		public static bool Emet { get; private set; }
		private static bool _radio; // on parle à sa faction, où qu'elle soit

		public static IEnumerable<string> Micros() { try { return Microphone.All.Select(m => m.Name); } catch (Exception) { return Array.Empty<string>(); } }

		private static bool Ouvrir()
		{
			if (_micro != null) return true;
			if (_panne) return false;
			try
			{
				string veut = Reglages.Moi.Micro ?? "";
				_micro = Microphone.All.FirstOrDefault(m => m.Name == veut) ?? Microphone.Default;
				if (_micro == null) { Souci = "Aucun micro trouvé."; _panne = true; return false; }
				_codeur ??= Codeur();
				_micro.Start();
				while (_micro.GetData(_lu) >= _lu.Length) { }
				_file.Clear(); _trames.Clear(); _conv.Vider();
				Souci = "";
				return true;
			}
			catch (Exception e) { Panne(e); return false; }
		}

		private static void Fermer()
		{
			try { _micro?.Stop(); } catch (Exception) { }
			_micro = null;
			(Emet, _niveau, _reste) = (false, 0f, 0);
			_file.Clear(); _trames.Clear();
		}

		private static void Panne(Exception e)
		{
			Foueville.Moi.Logger.Warn("Voix : " + e);
			Souci = "Le micro ne répond pas. Vérifie que Windows autorise les applications à s'en servir.";
			_micro = null;
			_panne = true;
		}

		public static OpusEncoder Codeur()
		{
#pragma warning disable CS0618
			return new OpusEncoder(Freq, 1, OpusApplication.OPUS_APPLICATION_VOIP) { Bitrate = 24000, Complexity = 4, SignalType = OpusSignal.OPUS_SIGNAL_VOICE, UseVBR = true };
#pragma warning restore CS0618
		}

		// Du micro (44 100 Hz) à la voix (48 000 Hz), sans déformer.
		public class Convertisseur
		{
			private const int Demi = 16, Pas = 64; // filtre de 32 points, table de 64 positions entre deux échantillons
			private static readonly float[][] _table = Table();
			private readonly float[] _passe = new float[Demi * 2];
			private double _pos;
			public void Vider() { Array.Clear(_passe); _pos = 0; }

			private static float[][] Table()
			{
				const double coupe = 20000.0 / 44100.0 * 2.0;
				var t = new float[Pas][];
				for (int p = 0; p < Pas; p++)
				{
					t[p] = new float[Demi * 2];
					double somme = 0;
					for (int k = 0; k < Demi * 2; k++)
					{
						double x = k - Demi + 1 - p / (double)Pas, a = Math.PI * x * coupe;
						double v = (Math.Abs(a) < 1e-9 ? 1.0 : Math.Sin(a) / a) * (0.5 + 0.5 * Math.Cos(Math.PI * Math.Clamp(x / Demi, -1.0, 1.0)));
						t[p][k] = (float)v;
						somme += v;
					}
					for (int k = 0; k < Demi * 2; k++) t[p][k] /= (float)somme;
				}
				return t;
			}

			public void Ajouter(byte[] d, int n, List<short> vers)
			{
				const double pas = 44100.0 / Freq;
				for (int i = 0; i + 1 < n; i += 2)
				{
					Array.Copy(_passe, 1, _passe, 0, _passe.Length - 1);
					_passe[^1] = (short)(d[i] | d[i + 1] << 8);
					while (_pos < 1.0)
					{
						float[] f = _table[(int)(_pos * Pas)];
						float s = 0f;
						for (int k = 0; k < f.Length; k++) s += f[k] * _passe[k];
						vers.Add((short)Math.Clamp(s, short.MinValue, short.MaxValue));
						_pos += pas;
					}
					_pos -= 1.0;
				}
			}
		}

		private static void Ecouter(bool tient, bool regarde)
		{
			bool continu = Reglages.Moi.VoixContinue;
			if (!tient && !continu && !regarde && _reste <= 0) { if (_micro != null) Finir(); return; }
			if (!Ouvrir()) return;
			int n;
			try { n = _micro.GetData(_lu); }
			catch (Exception e) { Panne(e); return; }
			if (n > 0) _conv.Ajouter(_lu, n, _file);
			while (_file.Count >= Trame)
			{
				var t = new short[Trame];
				_file.CopyTo(0, t, 0, Trame);
				_file.RemoveRange(0, Trame);
				double s = 0;
				foreach (short v in t) s += (double)v * v;
				float fort = (float)Math.Sqrt(s / Trame) / 32768f;
				// Échelle en décibels : 0 = silence (-60 dB), 1 = très fort.
				float db = Math.Clamp(1f + 20f * MathF.Log10(Math.Max(fort, 0.00001f)) / 60f, 0f, 1f);
				_niveau = Math.Max(db, _niveau * 0.85f);
				if (tient || continu && db * 100f >= Reglages.Moi.SeuilVoix) _reste = tient ? 8 : 20; // on ne coupe pas la fin des mots
				else if (_reste > 0) _reste--;
				if (_reste <= 0) { if (_trames.Count > 0) Envoyer(); Emet = false; continue; }
				Emet = true;
				var sortie = new byte[250];
#pragma warning disable CS0618
				int l = _codeur.Encode(t, 0, Trame, sortie, 0, sortie.Length);
#pragma warning restore CS0618
				_trames.Add(sortie[..l]);
				if (_trames.Count >= Paquet) Envoyer();
			}
		}

		private static void Finir() { if (_trames.Count > 0) Envoyer(); Fermer(); }

		private static void Envoyer()
		{
			_suite++;
			if (_echo) De(Main.myPlayer).Recevoir(_trames);
			if (Main.netMode == NetmodeID.MultiplayerClient && !_echo)
			{
				ModPacket p = Foueville.Moi.GetPacket();
				p.Write((byte)18);
				Ecrire(p, _trames, _radio);
				p.Send();
			}
			_trames.Clear();
		}

		private static void Ecrire(BinaryWriter w, List<byte[]> t, bool radio)
		{
			w.Write((byte)(t.Count | (radio ? 128 : 0)));
			foreach (byte[] x in t) { w.Write((byte)x.Length); w.Write(x); }
		}

		// ---- Réseau ----

		private static readonly float[] _jeton = new float[256];
		private static readonly uint[] _quand = new uint[256];
		public static int Relayes;

		public static void Recevoir(BinaryReader r, int de)
		{
			bool serveur = Main.netMode == NetmodeID.Server;
			int qui = serveur ? de : r.ReadByte(), n = r.ReadByte();
			bool radio = n >= 128;
			n &= 127;
			var t = new List<byte[]>();
			for (int i = 0; i < n; i++) t.Add(r.ReadBytes(r.ReadByte()));
			if (n is < 1 or > 6) return;
			if (!serveur)
			{
				if (!_panneSon && Jeu.Pret && Reglages.Moi.Voix && qui != Main.myPlayer && qui < 255 && !Coupe(Main.player[qui].name)) { De(qui).Radio = radio; De(qui).Recevoir(t); }
				return;
			}
			// Le serveur ne fait que passer la voix à ceux qui sont assez près. 50 trames par seconde au plus, avec un peu d'avance.
			if (Admin.EstMuet(de)) return;
			_jeton[de] = Math.Min(40f, _jeton[de] + (Main.GameUpdateCount - _quand[de]) * 55f / 60f);
			_quand[de] = Main.GameUpdateCount;
			if (_jeton[de] < n) return;
			_jeton[de] -= n;
			Vector3? ou = Factions.PosServeur(de);
			Faction equipe = radio ? Factions.DeJoueur(de) : null;
			if (radio ? equipe == null : ou == null) return;
			ModPacket p = null;
			for (int j = 0; j < 255; j++)
			{
				if (j == de || !Main.player[j].active) continue;
				if (radio ? Factions.DeJoueur(j) != equipe : Factions.PosServeur(j) is not { } la || Vector3.DistanceSquared(ou.Value, la) > Portee * Portee) continue;
				p = Foueville.Moi.GetPacket();
				p.Write((byte)18); p.Write((byte)de);
				Ecrire(p, t, radio);
				p.Send(j);
				Relayes++;
			}
		}

		// ---- Écoute ----

		private static readonly Dictionary<int, Ami> _amis = new();
		private static bool Coupe(string nom) => Reglages.Moi.JoueursCoupes.Contains(nom);
		private static bool _panneSon;
		private static Ami De(int j) { if (!_amis.TryGetValue(j, out Ami a)) _amis[j] = a = new Ami { Qui = j }; return a; }
		public static bool Parle(int j) => _amis.TryGetValue(j, out Ami a) && Main.GameUpdateCount - a.Dernier < 20;

		private class Ami
		{
			public int Qui;
			public bool Radio;
			public uint Dernier;
#pragma warning disable CS0618
			private readonly OpusDecoder _d = new(Freq, 1);
#pragma warning restore CS0618
			private DynamicSoundEffectInstance _s;
			private readonly List<byte[]> _attente = new();
			private bool _coule;

			public void Recevoir(List<byte[]> trames)
			{
				Dernier = Main.GameUpdateCount;
				float gain = Reglages.Moi.VolumeVoix / 100f * 1.4f;
				foreach (byte[] t in trames)
				{
					var pcm = new short[Trame];
					try
					{
#pragma warning disable CS0618
						if (_d.Decode(t, 0, t.Length, pcm, 0, Trame, false) != Trame) continue;
#pragma warning restore CS0618
					}
					catch (Exception) { continue; } // une trame abîmée ne doit pas couper la conversation
					var b = new byte[Trame * 2];
					for (int i = 0; i < Trame; i++)
					{
						int v = (int)(pcm[i] * gain);
						if (v is > 26000 or < -26000) v = Math.Sign(v) * (26000 + (int)(6700 * Math.Tanh((Math.Abs(v) - 26000) / 6700.0)));
						b[i * 2] = (byte)v; b[i * 2 + 1] = (byte)(v >> 8);
					}
					_attente.Add(b);
				}
				if (_attente.Count > 60) _attente.RemoveRange(0, _attente.Count - 20);
			}

			public void Tic()
			{
				try
				{
					if (_s == null) { if (_attente.Count == 0) return; _s = new DynamicSoundEffectInstance(Freq, AudioChannels.Mono); }
					Placer();
					if (_coule && _s.PendingBufferCount == 0) _coule = false;
					// Petite réserve de 120 ms avant de jouer : la connexion peut hoqueter sans hacher la voix.
					if (!_coule && _attente.Count < 6 && Main.GameUpdateCount - Dernier < 8) return;
					if (_attente.Count == 0) return;
					if (_s.PendingBufferCount > 30) { _attente.Clear(); return; } // trop de retard : on rattrape
					foreach (byte[] b in _attente) _s.SubmitBuffer(b);
					_attente.Clear();
					_coule = true;
					if (_s.State != SoundState.Playing) { _s.Play(); Placer(); }
				}
				catch (Exception e) { Foueville.Moi.Logger.Warn("Voix : " + e); _panneSon = true; Souci = "Impossible de jouer les voix sur ce PC."; Jeter(); }
			}

			private void Placer()
			{
				float vol = 1f, cote = 0f;
				if (Radio) vol = 0.85f; // la faction s'entend partout, sans direction
				else if (Qui != Main.myPlayer)
				{
					if (Jeu.PosDe(Qui) is not { } p) { _s.Volume = 0f; return; }
					(vol, cote) = Entendre(p - Jeu.Pos, Jeu.G.Player.Yaw);
				}
				_s.Volume = vol;
				_s.Pan = cote;
			}

			public void Jeter() { try { _s?.Dispose(); } catch (Exception) { } _s = null; _attente.Clear(); _coule = false; }
		}

		// Fort à côté, faible au loin, nul à 48 blocs ; à gauche ou à droite selon où l'on regarde.
		public static (float vol, float cote) Entendre(Vector3 vers, float yaw)
		{
			float d = vers.Length();
			float v = Math.Clamp(1f - (d - Proche) / (Portee - Proche), 0f, 1f);
			var droite = new Vector3(MathF.Cos(yaw), 0f, MathF.Sin(yaw));
			float c = d < 0.5f ? 0f : Vector3.Dot(vers / d, droite) * 0.75f * Math.Clamp(d / 4f, 0f, 1f);
			return (MathF.Pow(v, 1.5f), Math.Clamp(c, -1f, 1f));
		}

		public override void PostUpdateInput()
		{
			if (Main.dedServ || !Jeu.Pret || Main.gameMenu) return;
			bool onglet = MenuJeu.SurVoix && Fenetres.Ouverte == Fenetres.Sorte.Menu;
			if (!onglet) _echo = false;
			if (!Reglages.Moi.Voix) { if (_micro != null) Fermer(); return; }
			bool ecrit = Main.drawingPlayerChat || Main.editSign || Main.editChest || Saisie.Ouverte;
			bool faction = _equipe.Current && !ecrit && Factions.Mienne != null, tient = _touche.Current && !ecrit || faction || _echo;
			if (_equipe.JustPressed && !ecrit && Factions.Mienne == null) Ecran.Annoncer("Tu n'as pas de faction à qui parler");
			if (tient || !Emet)
			{
				if (_radio != faction && _trames.Count > 0) Envoyer(); // on ne mélange pas les deux dans un même envoi
				_radio = faction;
			}
			if (tient && _panne && _touche.JustPressed) Ecran.Annoncer(Souci);
			if (Main.netMode == NetmodeID.SinglePlayer && !onglet) { if (_micro != null) Fermer(); return; }
			Ecouter(tient, onglet);
			foreach (Ami a in _amis.Values.ToList()) a.Tic();
		}

		// ---- Affichage ----

		public static void Dessiner(SpriteBatch sb)
		{
			if (!Reglages.Moi.Voix) return;
			int y = Main.screenHeight - 150;
			if (Emet) { Ligne(sb, _radio ? "Tu parles à ta faction" : "Tu parles", y, _radio ? Jeu.Or : Rose, _niveau); y -= 28; }
			foreach (var (j, _) in _amis.OrderBy(a => a.Key))
				if (j != Main.myPlayer && j < 255 && Main.player[j].active && Parle(j)) 
				{
					bool radio = _amis[j].Radio;
					Ligne(sb, Main.player[j].name + (radio ? " (faction)" : ""), y, radio ? Jeu.Or : Cyan, 0.75f);
					y -= 28;
					if (!radio) Tete(sb, j);
				}
		}

		// Trois petites barres qui bougent au-dessus de la tête de celui qui parle.
		private static void Tete(SpriteBatch sb, int j)
		{
			if (Jeu.PosDe(j) is not { } p || Confort.VersEcran(p + Vector3.Up * 3.5f) is not { } e) return;
			float d = Vector3.Distance(p, Jeu.Pos);
			if (d > Portee) return;
			float k = Math.Clamp(14f / Math.Max(4f, d), 0.55f, 2.2f);
			int u = Math.Max(2, (int)(4 * k)), x = (int)e.X - u * 4, y = (int)e.Y;
			Dessin.Plein(sb, new Rectangle(x - u, y - u * 5, u * 10, u * 6), new Color(11, 14, 23) * 0.7f);
			for (int i = 0; i < 4; i++)
			{
				int h = u + (int)(u * 3f * (0.5f + 0.5f * MathF.Sin(Main.GlobalTimeWrappedHourly * 12f + i * 1.7f)));
				Dessin.Plein(sb, new Rectangle(x + i * u * 2 + u / 2, y - h, u, h), Color.Lerp(Cyan, Rose, i / 3f));
			}
		}

		private static void Ligne(SpriteBatch sb, string t, int y, Color c, float fort)
		{
			int l = (int)Dessin.Large(t, 0.9f) + 46;
			Dessin.Plein(sb, new Rectangle(12, y, l, 25), new Color(11, 14, 23) * 0.72f);
			for (int i = 0; i < 4; i++) // les mini blocs montent avec la voix
			{
				int h = 4 + (int)(12 * Math.Clamp(fort * (0.55f + 0.45f * MathF.Sin(Main.GlobalTimeWrappedHourly * 13f + i * 1.9f)), 0f, 1f));
				Dessin.Plein(sb, new Rectangle(19 + i * 5, y + 20 - h, 4, h), c);
			}
			Dessin.Texte(sb, t, 46, y + 3, null, 0.9f);
		}

		public static void Page(SpriteBatch sb, Rectangle z)
		{
			Reglages r = Reglages.Moi;
			bool B(int x, int y, int l, string t, Color c) => Dessin.Bouton(sb, new Rectangle(x, y, l, 40), t, c);
			int m = z.Width / 2 - 8, d = z.X + z.Width / 2 + 8;
			if (B(z.X, z.Y, m, r.Voix ? "Chat vocal : activé" : "Chat vocal : coupé", r.Voix ? Vert : Rouge)) { r.Voix = !r.Voix; if (!r.Voix) Tout(false); Garder(); }
			if (!r.Voix) { Dessin.Texte(sb, "Tu n'entends personne et ton micro n'écoute pas.", z.X, z.Y + 54, Pale, 0.95f); return; }
			string touche = Clavier.Touche("Foueville/Parler");
			if (B(d, z.Y, m, r.VoixContinue ? "Micro : dès que je parle" : "Micro : je tiens " + touche, Bleu)) { r.VoixContinue = !r.VoixContinue; Fermer(); Garder(); }

			int y0 = z.Y + 56;
			Dessin.Texte(sb, "Micro", z.X, y0, Jeu.Or, 0.95f);
			var tous = Micros().ToList();
			string nom = tous.Contains(r.Micro) ? r.Micro : tous.FirstOrDefault() ?? "Aucun micro trouvé";
			if (B(z.X, y0 + 24, m, Court(nom, m - 30), Bleu) && tous.Count > 1) { r.Micro = tous[(tous.IndexOf(nom) + 1) % tous.Count]; _panne = false; Fermer(); Garder(); }
			var barre = new Rectangle(d, y0 + 24, m, 40);
			Dessin.Creux(sb, barre);
			const int nb = 22;
			for (int i = 0; i < nb; i++)
			{
				float k = i / (nb - 1f);
				Dessin.Plein(sb, new Rectangle(barre.X + 12 + i * (barre.Width - 24) / nb, barre.Y + 13, (barre.Width - 24) / nb - 4, 14), k < _niveau ? Color.Lerp(Cyan, Rose, k) : new Color(34, 42, 61));
			}
			Dessin.Texte(sb, "Niveau", d, y0, Jeu.Or, 0.95f);
			if (r.VoixContinue)
			{
				int s = barre.X + 12 + (int)((barre.Width - 24) * r.SeuilVoix / 100f);
				Dessin.Plein(sb, new Rectangle(s, barre.Y + 6, 2, 28), Color.White);
			}

			int y1 = y0 + 80;
			void Reglette(int x, string t, int v, int min, int max, int pas, Action<int> mettre)
			{
				Dessin.Texte(sb, t, x, y1, Jeu.Or, 0.95f);
				if (B(x, y1 + 24, 48, "-", Bleu)) { mettre(Math.Max(min, v - pas)); Garder(); }
				Dessin.Texte(sb, v + " %", x + 48 + 58, y1 + 34, null, 1f, 0.5f);
				if (B(x + 164, y1 + 24, 48, "+", Bleu)) { mettre(Math.Min(max, v + pas)); Garder(); }
			}
			Reglette(z.X, "Volume des voix", r.VolumeVoix, 0, 200, 10, v => r.VolumeVoix = v);
			if (r.VoixContinue) Reglette(z.X + 232, "Sensibilité", r.SeuilVoix, 5, 90, 5, v => r.SeuilVoix = v);
			if (B(d + m - 220, y1 + 24, 220, _echo ? "Arrêter l'essai" : "M'entendre", _echo ? Rouge : Vert)) { _echo = !_echo; _panne = false; }

			int y2 = y1 + 80;
			if (Souci != "") { Dessin.Texte(sb, Souci, z.X, y2, new Color(255, 150, 140), 0.85f); y2 += 24; }
			var gens = Main.player.Where(p => p.active && p.whoAmI != Main.myPlayer).OrderBy(p => p.name).Take(6).ToList();
			Dessin.Texte(sb, gens.Count == 0 ? $"On t'entend jusqu'à {(int)Portee} blocs. Ta faction t'entend partout avec la touche {Clavier.Touche("Foueville/ParlerFaction")}." : "Couper quelqu'un, pour toi seul", z.X, y2, gens.Count == 0 ? Pale : Jeu.Or, 0.95f);
			for (int i = 0; i < gens.Count; i++)
			{
				string q = gens[i].name;
				bool coupe = Coupe(q);
				int w = (z.Width - 16) / 3;
				if (Dessin.Bouton(sb, new Rectangle(z.X + i % 3 * (w + 8), y2 + 24 + i / 3 * 42, w, 38), Court(coupe ? q + " (coupé)" : q, w - 24), coupe ? Rouge : Bleu) ) { if (!r.JoueursCoupes.Remove(q)) r.JoueursCoupes.Add(q); Garder(); }
			}
		}

		private static string Court(string t, int l) { if (Dessin.Large(t) <= l) return t; while (t.Length > 3 && Dessin.Large(t + "...") > l) t = t[..^1]; return t + "..."; }
		private static void Garder() { try { Reglages.Moi.SaveChanges(); } catch (Exception e) { Foueville.Moi.Logger.Warn("Réglages : " + e.Message); } }
	}
}
