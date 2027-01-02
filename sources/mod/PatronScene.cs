using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using ReLogic.Content;
using Terraria;
using Terraria.Audio;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Net;
using TerraVoxel.Net.Game;
using TerraVoxel.Physics;

namespace Foueville
{
	// La mise en scène du Grand Patron : la convocation, l'arrivée filmée, ses dialogues, sa musique, sa chute et le rapport de fin.
	public class PatronScene : ModSystem
	{
		// ---- Les messages entre l'hôte et les joueurs (paquet 22) ----

		public static void Ecrire(BinaryWriter w, Vector3 v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
		public static Vector3 Lire(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

		public static void Envoyer(byte quoi, Action<BinaryWriter> dedans)
		{
			if (Main.netMode != NetmodeID.Server) return;
			ModPacket p = Foueville.Moi.GetPacket();
			p.Write((byte)22); p.Write(quoi);
			dedans(p);
			p.Send();
		}

		public static void Recevoir(BinaryReader r)
		{
			byte quoi = r.ReadByte();
			if (Main.netMode != NetmodeID.MultiplayerClient) return;
			switch (quoi)
			{
				case 0: (CombatDuPatron.Arene, CombatDuPatron.AreneVue, CombatDuPatron.Revanche) = (Lire(r), Main.GameUpdateCount + 1, r.ReadBoolean()); break;
				case 1: { Vector3 c = Lire(r); CombatDuPatron.Gagner(c, r.ReadString()); break; }
				case 2: { Vector3 ou = Lire(r); Convoque(ou, r.ReadString()); break; }
				case 3: PatronPieges.Recevoir(r); break;
				case 4: { var l = new List<int>(); for (int n = r.ReadByte(); n > 0; n--) l.Add(r.ReadByte()); Virer(l); break; }
				case 6: { string cle = r.ReadString(); Dire(cle, r.ReadString()); break; }
				case 7: PatronApparition.Recevoir(r); break;
				case 10: Ascenseurs.Lire(r); break;
				case 11: Ascenseurs.Recevoir(r.ReadByte()); break;
				case 12: Failles.Lire(r); break;
				case 13: Rachat.Lire(r); break;
				case 8: Tour.Voir(r.ReadByte()); break;
				case 9: { string cle = r.ReadString(); Humeur.Entendre(cle, r.ReadString()); break; }
			}
		}

		public static void Oublier()
		{
			_mots.Clear(); Vires.Clear(); _mot = _rapport = null;
			(_secousse, _film, _attente, _retour, _depuisMort, _vuArrivee, _renouveles, _appelant, _couleurRapport) = (0f, 0, 0, null, -1f, false, 0, -1, 0f);
			if (_montant) { _montant = false; }
		}

		// ---- La convocation : l'ascenseur vers le toit du siège ----

		private static int _attente, _appelant = -1, _montee, _renouveles;
		private static bool _montant;
		private static Vector3? _retour;

		// Chez l'hôte. Renvoie faux si le combat ne peut pas commencer.
		public static bool Convoquer(int qui)
		{
			if (!Siege.Debout) { if (Sceaux.SansLune) Siege.Force = true; Factions.Dire(Main.netMode == NetmodeID.Server ? qui : -1, !Etat.Fonde ? "Il faut d'abord fonder le village." : NPC.downedMoonlord ? "Le siège de MiniCorp est en train de sortir du ciel : reste un peu près du village." : "Le siège de MiniCorp n'apparaît qu'après la chute du Seigneur de la Lune.", Jeu.Rouge); return false; }
			if (_attente > 0) return false;
			(_attente, _appelant) = (60 * 9, qui);
			if (Main.netMode == NetmodeID.Server) { Vector3 ou = Factions.PosServeur(qui) ?? Siege.Centre; Envoyer(2, p => { Ecrire(p, ou); p.Write(Main.player[qui].name); }); }
			else Convoque(Jeu.Pos, Main.LocalPlayer.name);
			return true;
		}

		private static void Attendre()
		{
			if (Main.netMode == NetmodeID.MultiplayerClient || _attente <= 0 || --_attente > 0) return;
			if (!CombatDuPatron.Presents().Any(p => p.Debout && Vector3.Distance(p.Pied, Siege.Centre) < 50f)) { Factions.Dire(-1, "Personne au dernier étage : le Grand Patron ne s'est pas déplacé.", Jeu.Or); return; }
			if (Main.netMode == NetmodeID.SinglePlayer) { Jeu.Methode(typeof(VoxelGame), "SummonBoss", typeof(int), typeof(Vector3?)).Invoke(Jeu.G, new object[] { Patron.Id, null }); return; }
			NetMobServer m = NetGlue.Server?.Mobs;
			if (m == null) return;
			lock (typeof(NetGlue).GetField("Gate", Jeu.Tout)?.GetValue(null) ?? m)
			{
				int sorte = (int)Jeu.Methode(typeof(VoxelGame), "NetServerKindOf", typeof(NetMobServer), typeof(int)).Invoke(null, new object[] { m, Patron.Id });
				m.Mobs.SpawnEncounter(sorte, Siege.Centre + Vector3.Up * 40f, -1, Siege.Centre);
			}
		}

		private static void Convoque(Vector3 ou, string nom)
		{
			_renouveles = 0;
			if (!Jeu.Pret) return;
			if (Main.LocalPlayer.dead || Vector3.Distance(ou, Jeu.Pos) > 70f) { Jeu.Dire($"{nom} est convoqué au siège de MiniCorp. Écris /reunion pour monter aussi.", new Color(236, 110, 255)); return; }
			Jeu.Dire("Le Grand Patron vous attend au dernier étage. L'ascenseur monte...", new Color(236, 110, 255));
			(_montee, _montant) = (150, true);
		}

		// La commande /reunion : rejoindre le combat, ou y retourner après une mort.
		public static void Rejoindre()
		{
			bool la = CombatDuPatron.AreneVue != 0 && CombatDuPatron.LePatron() != null;
			if (!Siege.Debout || !la && _attente <= 0 && _montee <= 0 && Main.netMode == NetmodeID.SinglePlayer) { Jeu.Dire("Aucune réunion en cours.", Jeu.Or); return; }
			if (Main.LocalPlayer.dead) { Jeu.Dire("Il faut d'abord revenir à la vie.", Jeu.Rouge); return; }
			if (Vector3.Distance(Jeu.Pos, Siege.Centre) < 50f) { Jeu.Dire("Tu y es déjà.", Jeu.Or); return; }
			if (_renouveles >= Contrats) { Jeu.Dire("Ton contrat ne sera plus renouvelé. Supporte les autres d'en bas !", Jeu.Rouge); return; }
			if (_morts > 0) { _renouveles++; _morts = 0; }
			(_montee, _montant) = (60, true);
			Jeu.Dire("L'ascenseur monte...", new Color(236, 110, 255));
		}

		private const int Contrats = 3;
		private static int _morts;
		public static void Tombe() { if (CombatDuPatron.AreneVue != 0 && Jeu.Pret && Vector3.Distance(Jeu.Pos, CombatDuPatron.Arene) < 70f) _morts = 1; }
		public static void Revient()
		{
			if (_morts == 0 || !Siege.Debout) return;
			int reste = Contrats - _renouveles;
			Jeu.Dire(reste > 0 ? $"Ton contrat est renouvelé : écris /reunion pour y retourner (encore {reste} fois)." : "Fin de contrat. Encourage les autres !", new Color(236, 110, 255));
		}

		private static void Monter()
		{
			if (!_montant || --_montee > 0) return;
			_montant = false;
			if (Main.LocalPlayer.dead) return;
			if (Vector3.Distance(Jeu.Pos, Siege.Centre) > 50f) _retour = Jeu.Pos;
			float a = (Main.myPlayer % 9 - 4) * 2.4f;
			Jeu.Aller(Siege.Centre + new Vector3(a, 0f, -23f)); // on arrive face à lui
			Jeu.G.Player.Yaw = MathF.PI; // tourné vers le milieu
			SoundEngine.PlaySound(SoundID.Item6);
		}

		// ---- La musique ----

		public static int Musique()
		{
			Mob b = CombatDuPatron.LePatron();
			if (b == null) return MusicID.LunarBoss;
			int coup = PatronDessin.Coup;
			if (coup == CombatDuPatron.Agonie) return 0;
			if (Deux.Actif && Piste("Patron2D") is > 0 and var d) return d; // remis à plat, même la musique redevient une vieille console
			int p = Piste("Patron" + (coup == CombatDuPatron.Final ? 3 : Math.Clamp(b.Phase, 0, 2) + 1));
			return p > 0 ? p : MusicID.LunarBoss;
		}

		private static int Piste(string nom) => MusicLoader.GetMusicSlot(Foueville.Moi, "Music/" + nom);
		private static int _piste;
		private static float _place = 1f;

		// Ses musiques s'enchaînent net, et celle du combat reprend où elle en était après un passage en 2D.
		private static void Enchainer(On_Main.orig_UpdateAudio_DecideOnNewMusic orig, Main moi)
		{
			orig(moi);
			if (Main.gameMenu || Main.musicBox2 >= 0 || !Jeu.Pret) { _piste = 0; return; }
			bool la = CombatDuPatron.AreneVue != 0 && CombatDuPatron.LePatron() != null && Vector3.Distance(Jeu.Pos, CombatDuPatron.Arene) < 120f;
			int veut = la ? Musique() : _depuisMort >= 3.6f ? Piste("PatronFin") : _depuisMort >= 0f ? 0 : Failles.Dedans ? Piste("Patron2D") : Jeu.BossPresent ? -1 : Siege.EtageDe(Jeu.Pos) >= 0 ? Piste("Patron1") : Rachat.Musique is > 0 and var ra ? Piste("Patron" + ra) : -1;
			if (veut < 0) { _piste = 0; return; }
			Main.newMusic = veut;
			if (veut != _piste && veut > 0 && Main.musicFade[veut] <= 0f) _place = 1f;
			int fond = la && Deux.Actif ? Piste("Patron" + (Math.Clamp(CombatDuPatron.LePatron().Phase, 0, 2) + 1)) : 0;
			for (int i = 1; i < Main.musicFade.Length; i++)
				if (i == fond) { if (Main.musicFade[i] > 0f) Main.musicFade[i] = 0.02f; } // tout bas, mais elle avance encore
				else if (i != veut && Main.musicFade[i] > 0f) Main.musicFade[i] = Math.Max(0f, Main.musicFade[i] - 0.05f);
			_place = MathHelper.Lerp(_place, Parle ? 0.42f : 1f, 0.12f); // la musique lui laisse la place quand il parle
			if (veut > 0) Main.musicFade[veut] = _place;
			_piste = veut;
		}

		// ---- Ce qu'il dit : sa voix, et un bandeau où le texte s'écrit en même temps ----

		private static readonly Queue<(string Cle, string Nom)> _mots = new();
		private static string _mot;
		private static float _tMot, _dureeMot;
		private static int _lettres;
		private static ReLogic.Utilities.SlotId _voix;
		private static Asset<Texture2D> _tete;
		internal static Action<string> Essai;
		public static bool Parle => _mot != null && _tMot < _dureeMot;

		public static void Dire(string cle, string nom = null, bool partout = false)
		{
			if (Main.netMode == NetmodeID.Server) { Envoyer(6, p => { p.Write(cle); p.Write(nom ?? ""); }); Essai?.Invoke(Repliques.Dire(cle, nom)); return; }
			if (Main.dedServ || !Jeu.Pret || !partout && Vector3.Distance(Jeu.Pos, CombatDuPatron.Arene) > 120f) return;
			while (_mots.Count > 1) _mots.Dequeue();
			_mots.Enqueue((cle, nom));
		}

		private static void Parler(float dt)
		{
			if (_mot != null && _mots.Count > 0 && _tMot > _dureeMot + 0.25f) _mot = null; // il enchaîne sans traîner
			if (_mot == null)
			{
				if (_mots.Count == 0) return;
				var (cle, nom) = _mots.Dequeue();
				(_mot, _tMot, _lettres) = (Repliques.Dire(cle, nom), 0f, 0);
				float d = Repliques.Duree(cle);
				_dureeMot = d > 0f ? d : _mot.Length / 20f;
				if (d > 0f)
				{
					if (SoundEngine.TryGetActiveSound(_voix, out ActiveSound avant)) avant.Stop();
					_voix = SoundEngine.PlaySound(new SoundStyle("Foueville/Sons/Voix/" + cle) { Volume = 1f, MaxInstances = 2 });
				}
			}
			_tMot += dt;
			_lettres = (int)Math.Min(_mot.Length, _mot.Length * Math.Clamp(_tMot / (_dureeMot * 0.92f), 0f, 1f));
			if (_tMot > _dureeMot + 2f) _mot = null;
		}

		// ---- Le joueur viré ----

		public static readonly List<(int Id, float Reste)> Vires = new();

		public static void Virer(List<int> qui)
		{
			if (Main.netMode == NetmodeID.Server) { Envoyer(4, p => { p.Write((byte)qui.Count(x => x >= 0)); foreach (int x in qui) if (x >= 0) p.Write((byte)x); }); return; }
			Vires.Clear();
			foreach (int x in qui) Vires.Add((x, 8f));
			if (qui.Count > 0) SoundEngine.PlaySound(new SoundStyle("Foueville/Sons/Tampon") { Volume = 1f });
		}

		public static Vector3? Place(int id)
		{
			if (id == Main.myPlayer) return Main.LocalPlayer.dead ? null : Jeu.Pos;
			return NetGlue.Client != null && NetGlue.Client.Others.TryGetValue(id, out var s) ? new Vector3(s.X, s.Y, s.Z) : null;
		}

		// ---- La caméra ----

		private delegate void OrigCamera(VoxelGame g, out Vector3 oeil, out Vector3 regard);
		private delegate void HookCamera(OrigCamera orig, VoxelGame g, out Vector3 oeil, out Vector3 regard);
		private static float _secousse, _depuisMort = -1f, _couleurRapport;
		private static int _film; // 1 : l'arrivée, 2 : la mort
		private static bool _vuArrivee, _cache;
		private static VoxelGame.CameraMode _avant;
		private static long _quand;
		private static string _rapport;
		public static bool EnFilm => _film != 0;
		public static float Clarte => _film == 2 && _depuisMort is > 3.6f and < 4.2f ? 2.5f : 1f;

		public static void Secouer(float f) => _secousse = Math.Min(1.2f, Math.Max(_secousse, f));

		public override void Load()
		{
			if (Main.dedServ) return;
			_tete = Mod.Assets.Request<Texture2D>("Images/PatronPortrait");
			Protection.Brancher(typeof(VoxelGame), "PlaceCamera", (HookCamera)Placer, typeof(Vector3).MakeByRefType(), typeof(Vector3).MakeByRefType());
			Main.OnPostDraw += Dessiner;
			On_Main.UpdateAudio_DecideOnNewMusic += Enchainer;
		}

		public override void Unload() => Main.OnPostDraw -= Dessiner;
		public override void OnWorldUnload() => Finir();

		private static void Vue(VoxelGame.CameraMode m) { if (Jeu.G is { } g) typeof(VoxelGame).GetProperty("Camera", Jeu.Tout)?.GetSetMethod(true)?.Invoke(g, new object[] { m }); }

		private static void Filmer(int quoi)
		{
			if (_film != 0 || Cinema.EnCours || !Jeu.Pret || Main.LocalPlayer.dead) return;
			(_film, _cache, _avant) = (quoi, Main.hideUI, Jeu.G.Camera);
			Main.hideUI = true;
			Vue(VoxelGame.CameraMode.Behind);
		}

		private static void Finir()
		{
			if (_film == 0) return;
			_film = 0;
			Main.hideUI = _cache;
			Vue(_avant);
		}

		private static float Doux(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0f, 1f); return x * x * (3f - 2f * x); }

		// Où se trouve la caméra pendant l'arrivée, par rapport au centre du toit. Il tombe à 5,3 secondes, le visage tourné vers -Z.
		public static (Vector3 Oeil, Vector3 Vers) Arrivee(float t)
		{
			if (t < 1.9f) { float u = Doux(-0.6f, 2.2f, t); return (new(0f, 50f - 9f * u, -14f + 3f * u), new(0f, 0f, 2f)); }
			if (t < 3.7f) { float u = Doux(1.7f, 3.9f, t); return (new(7f - 5f * u, 2.4f, -25f + 3f * u), new(0f, 8f + 26f * u * u, 20f)); }
			if (t < 5.9f) { float q = Math.Clamp((t - 3.4f) / 1.9f, 0f, 1f); return (new(3.5f, 1.8f, -19f), new(0f, Math.Min(46f, 80f * (1f - q * q)) + 5.5f, 0f)); }
			{ float u = Doux(5.7f, 9.3f, t), a = MathHelper.Lerp(-0.55f, 0.32f, u), d = MathHelper.Lerp(18.5f, 15f, u); return (new(MathF.Sin(a) * d, MathHelper.Lerp(5f, 8.6f, u), -MathF.Cos(a) * d), new(0f, 8f, 0f)); }
		}

		public static (Vector3 Oeil, Vector3 Vers) Chute(float t)
		{
			float u = Doux(0f, 8f, t), a = -0.5f + 0.95f * u, d = MathHelper.Lerp(14f, 17f, u);
			return (new(MathF.Sin(a) * d, MathHelper.Lerp(4f, 6.5f, u), -MathF.Cos(a) * d), new(0f, t < 4f ? 6f : MathHelper.Lerp(8f, 2.5f, Doux(4f, 8f, t)), 0f));
		}

		private static void Placer(OrigCamera orig, VoxelGame g, out Vector3 oeil, out Vector3 regard)
		{
			orig(g, out oeil, out regard);
			long n = Stopwatch.GetTimestamp();
			float dt = Math.Clamp((n - _quand) / (float)Stopwatch.Frequency, 0f, 0.1f);
			_quand = n;
			if (_film != 0)
			{
				bool un = _film == 1;
				float t = un ? PatronDessin.Heure : _depuisMort, fin = un ? Doux(8.9f, 9.9f, t) : Doux(8.2f, 9.2f, t);
				Mob b = un ? CombatDuPatron.LePatron() : null;
				if (un && (b == null || PatronDessin.Coup != CombatDuPatron.Arrive) || fin >= 1f || !un && _depuisMort < 0f) Finir();
				else
				{
					var (o, v) = un ? Arrivee(t) : Chute(t);
					Vector3 c = un ? CombatDuPatron.Arene : PatronDessin.Tombe;
					if (!un) { float cap = PatronDessin.Cap; var r = Matrix.CreateRotationY(-cap); o = Vector3.Transform(o, r); }
					oeil = Vector3.Lerp(c + o, g.Player.EyePosition, fin);
					regard = Vector3.Normalize(Vector3.Lerp(Vector3.Normalize(c + v - (c + o)), g.Player.LookDirection, fin));
					if (fin > 0.9f && g.Camera != VoxelGame.CameraMode.FirstPerson) Vue(VoxelGame.CameraMode.FirstPerson);
				}
			}
			if (_secousse > 0f)
			{
				float h = Main.GlobalTimeWrappedHourly, f = _secousse * _secousse * 0.45f;
				oeil += new Vector3(MathF.Sin(h * 71f), MathF.Sin(h * 83f + 1f), MathF.Sin(h * 64f + 2f)) * f;
				_secousse = Math.Max(0f, _secousse - dt * 2.2f);
			}
		}

		// ---- À chaque instant ----

		public static void Mort(string rapport)
		{
			if (!Jeu.Pret) return;
			PatronDessin.Mourir();
			(_rapport, _depuisMort, _couleurRapport) = (rapport, 0f, 0f);
			_mots.Clear(); _mot = null;
			Vires.Clear();
			Dire(CombatDuPatron.Revanche ? "rev2" : "fin");
			Filmer(2);
			_boum = false;
		}
		private static bool _boum;

		public override void PostUpdateEverything()
		{
			Attendre();
			if (Main.dedServ || Main.gameMenu || !Jeu.Pret) return;
			const float dt = 1f / 60f;
			Monter();
			Parler(dt);
			for (int i = Vires.Count - 1; i >= 0; i--) { Vires[i] = (Vires[i].Id, Vires[i].Reste - dt); if (Vires[i].Reste <= 0f) Vires.RemoveAt(i); }
			Mob b = CombatDuPatron.AreneVue == 0 ? null : CombatDuPatron.LePatron();
			if (b == null) _vuArrivee = false;
			else if (!_vuArrivee && PatronDessin.Coup == CombatDuPatron.Arrive && Siege.Debout && Vector3.Distance(Jeu.Pos, CombatDuPatron.Arene) < 45f && PatronDessin.Heure < 3f) { _vuArrivee = true; Filmer(1); Son("Monte"); }
			if (b != null && PatronDessin.Coup == CombatDuPatron.Arrive) { float t = PatronDessin.Heure; if (t > 5.3f && t < 5.6f && !_boum) { _boum = true; Son("Boum"); Secouer(1.2f); } }
			else if (b != null) _boum = false;
			if (_depuisMort >= 0f)
			{
				float avant = _depuisMort;
				_depuisMort += dt;
				if (avant < 3.6f && _depuisMort >= 3.6f) { Son("Boum"); Son("Cloche"); Secouer(1.2f); }
				if (avant < 8f && _depuisMort >= 8f) SoundEngine.PlaySound(SoundID.AchievementComplete);
				if (avant < 26f && _depuisMort >= 26f) Rentrer();
				if (_depuisMort > 30f) (_depuisMort, _rapport) = (-1f, null);
			}
		}

		public override void PostUpdateInput()
		{
			if (Main.dedServ || Main.gameMenu || _film == 0) return;
			Main.playerInventory = Main.drawingPlayerChat = Main.ingameOptionsWindow = false;
			Fenetres.Ouverte = Fenetres.Sorte.Rien;
			bool Presse(Keys k) => Main.keyState.IsKeyDown(k) && Main.oldKeyState.IsKeyUp(k);
			float t = _film == 1 ? PatronDessin.Heure : _depuisMort;
			if (Main.LocalPlayer.dead || t > 0.8f && (Presse(Keys.Space) || Presse(Keys.Enter) || Presse(Keys.Escape))) Finir();
		}

		private static void Rentrer()
		{
			if (_retour is not { } p || Main.LocalPlayer.dead || Vector3.Distance(Jeu.Pos, Siege.Centre) > 50f) { _retour = null; return; }
			_retour = null;
			Jeu.Aller(p);
			SoundEngine.PlaySound(SoundID.Item6);
		}

		private static void Son(string n) => SoundEngine.PlaySound(new SoundStyle("Foueville/Sons/" + n) { Volume = 1f });

		// ---- À l'écran ----

		private static void Dessiner(GameTime _)
		{
			if (Main.dedServ || Main.gameMenu || !Jeu.Pret) return;
			Mob b = CombatDuPatron.AreneVue == 0 ? null : CombatDuPatron.LePatron();
			if (_film == 0 && _mot == null && _depuisMort < 0f && b == null && !_montant) return;
			SpriteBatch sb = Main.spriteBatch;
			PlayerInput.SetZoom_UI();
			sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Main.UIScaleMatrix);
			try { Ecran_(sb, b, Main.screenWidth, Main.screenHeight); }
			finally { sb.End(); PlayerInput.SetZoom_Unscaled(); }
		}

		private static readonly Color RoseC = new(236, 68, 255), CyanC = new(55, 213, 252);

		private static void Ecran_(SpriteBatch sb, Mob b, int l, int h)
		{
			float t = PatronDessin.Heure;
			int bande = 0;
			if (_montant) Dessin.Plein(sb, new Rectangle(0, 0, l + 2, h + 2), Color.Black * Math.Clamp(1f - (_montee - 5) / 30f, 0f, 1f));
			if (_film != 0)
			{
				bool un = _film == 1;
				float ft = un ? t : _depuisMort, fin = un ? Doux(8.9f, 9.9f, ft) : Doux(8.2f, 9.2f, ft), noir = un ? Math.Max(1f - Doux(0.1f, 1f, ft), Math.Max(1f - Doux(0f, 0.25f, Math.Abs(ft - 1.9f)), 1f - Doux(0f, 0.18f, Math.Abs(ft - 3.7f)))) : 0f;
				if (!un && ft is > 3.55f and < 4.6f) Dessin.Plein(sb, new Rectangle(0, 0, l + 2, h + 2), Color.White * (1f - Doux(3.6f, 4.6f, ft)));
				if (noir > 0f) Dessin.Plein(sb, new Rectangle(0, 0, l + 2, h + 2), Color.Black * noir);
				bande = (int)(h * 0.12f * (1f - fin));
				Dessin.Plein(sb, new Rectangle(0, 0, l + 2, bande), Color.Black);
				Dessin.Plein(sb, new Rectangle(0, h - bande, l + 2, bande + 2), Color.Black);
				if (un)
				{
					float a = Doux(0.5f, 0.9f, ft) * (1f - Doux(1.5f, 1.8f, ft)), c = Doux(6.1f, 6.5f, ft) * (1f - Doux(8.7f, 9.1f, ft));
					if (a > 0f) Dessin.Texte(sb, "Siège de MiniCorp, dernier étage", l / 2f, h - bande * 0.5f - 15f, Color.White * a, 1.2f, 0.5f);
					if (c > 0f)
					{
						float e = Math.Min(2.6f, l / 620f), x = l * 0.5f - 40f * (1f - Doux(6.1f, 7f, ft));
						Dessin.Plein(sb, new Rectangle(0, (int)(h * 0.64f), (int)(l * Doux(6f, 6.6f, ft)) + 2, (int)(64f * e)), new Color(8, 8, 24) * (0.72f * c));
						Dessin.Plein(sb, new Rectangle(0, (int)(h * 0.64f), (int)(l * Doux(6f, 6.6f, ft)) + 2, 3), CyanC * c);
						Dessin.Plein(sb, new Rectangle(l - (int)(l * Doux(6f, 6.6f, ft)), (int)(h * 0.64f + 64f * e) - 3, l + 2, 3), RoseC * c);
						Dessin.Texte(sb, CombatDuPatron.Revanche ? "LE GRAND PATRON, LA REVANCHE" : "LE GRAND PATRON", x, h * 0.64f + 6f * e, Color.White * c, e, 0.5f);
						Dessin.Texte(sb, CombatDuPatron.Revanche ? "Il a racheté toutes les actions" : "Fondateur, directeur et unique actionnaire", x, h * 0.64f + 40f * e, RoseC * c, e * 0.5f, 0.5f);
					}
					if (ft < 8f) Dessin.Texte(sb, "Espace pour passer", l - 24f, h - bande * 0.5f - 11f, new Color(150, 156, 180) * Doux(1f, 1.6f, ft), 0.8f, 1f);
				}
			}
			if (_mot != null)
			{
				string dit = _mot[..Math.Min(_mot.Length, Math.Max(0, _lettres))];
				float a = Math.Min(1f, _tMot * 6f) * Math.Min(1f, (_dureeMot + 2f - _tMot) * 4f), e = Math.Min(1.15f, (l - 180f) / Math.Max(1f, Dessin.Large(_mot)));
				int large = (int)Dessin.Large(_mot, e) + 118, y = _film != 0 ? bande + 18 : 148;
				var r = new Rectangle((l - large) / 2, y, large, 66);
				Dessin.Plein(sb, r, new Color(10, 10, 30) * (0.86f * a));
				Dessin.Plein(sb, new Rectangle(r.X, r.Y, r.Width, 3), CyanC * a); Dessin.Plein(sb, new Rectangle(r.X, r.Bottom - 3, r.Width, 3), RoseC * a);
				if (_tete.Value is { } tx) { float k = 60f / tx.Height, saut = Parle ? MathF.Abs(MathF.Sin(_tMot * 22f)) * 4f : 0f; sb.Draw(tx, new Vector2(r.X + 46 - tx.Width * k / 2f, r.Y + 3 - saut), null, Color.White * a, 0f, Vector2.Zero, k, SpriteEffects.None, 0f); }
				Dessin.Texte(sb, "Le Grand Patron", r.X + 92, r.Y + 8, RoseC * a, 0.8f);
				Dessin.Texte(sb, dit, r.X + 92, r.Y + 30, Color.White * a, e);
			}
			if (_film == 0 && b != null)
			{
				foreach (var (id, reste) in Vires)
				{
					if (reste < 0.5f) continue;
					bool moi = id == Main.myPlayer;
					string m = moi ? "TU ES VIRÉ : cours, et loin des autres !" : Main.player[id].name + " est viré : éloigne-toi !";
					Dessin.Texte(sb, m, l / 2f, h * 0.30f + (moi ? 0f : 34f), (moi ? RoseC : Color.White) * (0.7f + 0.3f * MathF.Sin(Main.GlobalTimeWrappedHourly * 14f)), moi ? 1.5f : 1.1f, 0.5f);
				}
				int coup = PatronDessin.Coup;
				if (coup == CombatDuPatron.Final && t > 2f)
				{
					int s = (int)MathF.Ceiling(Math.Max(0f, CombatDuPatron.DureeFinal - 1f - t));
					float bat = 1f - (t - MathF.Floor(t));
					Dessin.Texte(sb, s.ToString(), l / 2f, h * 0.20f, (s <= 10 ? new Color(255, 120, 60) : Color.White), 2.6f + 0.5f * bat * bat, 0.5f);
				}
				string aide = coup switch { CombatDuPatron.Pause => "Pause café : frappe maintenant !", CombatDuPatron.Agonie => "Achève-le !", CombatDuPatron.Horloge when t < 3.5f => "Saute les petites aiguilles, fuis la grande", CombatDuPatron.SolPiege when t < 2.5f => "Quitte les cases roses", CombatDuPatron.Mains when t < 2f => "Écarte-toi, puis saute l'onde", _ => null };
				if (aide != null) Dessin.Texte(sb, aide, l / 2f, h * 0.68f, (coup is CombatDuPatron.Pause or CombatDuPatron.Agonie ? new Color(140, 255, 160) : CyanC) * (0.75f + 0.25f * MathF.Sin(Main.GlobalTimeWrappedHourly * 8f)), 1.15f, 0.5f);
			}
			// Le rapport de fin.
			if (_rapport != null && _depuisMort > 8.4f)
			{
				float a = Doux(8.4f, 9.2f, _depuisMort) * (1f - Doux(28f, 29.5f, _depuisMort));
				string[] li = _rapport.Split('\n');
				int large = (int)Math.Max(430f, li.Max(x => Dessin.Large(x)) + 60f), haut = 104 + li.Length * 34;
				var r = new Rectangle((l - large) / 2, (int)(h * 0.16f), large, haut);
				Dessin.Plein(sb, r, new Color(10, 10, 30) * (0.88f * a));
				Dessin.Plein(sb, new Rectangle(r.X, r.Y, r.Width, 4), CyanC * a); Dessin.Plein(sb, new Rectangle(r.X, r.Bottom - 4, r.Width, 4), RoseC * a);
				Dessin.Texte(sb, "DÉMISSION ACCEPTÉE", l / 2f, r.Y + 18, Jeu.Or * a, 1.5f, 0.5f);
				for (int i = 0; i < li.Length; i++) { float v = Doux(9f + i * 0.5f, 9.4f + i * 0.5f, _depuisMort) * a; Dessin.Texte(sb, li[i], l / 2f, r.Y + 68 + i * 34, (i == 1 ? RoseC : Color.White) * v, 1f, 0.5f); }
				if (_retour != null && _depuisMort is > 14f and < 26f) Dessin.Texte(sb, $"Retour dans {(int)MathF.Ceiling(26f - _depuisMort)} s", l / 2f, r.Bottom + 12, new Color(170, 176, 200) * a, 0.9f, 0.5f);
			}
		}
	}

	public class PatronJoueur : ModPlayer
	{
		public override void Kill(double degats, int sens, bool pvp, Terraria.DataStructures.PlayerDeathReason raison) { if (Player.whoAmI == Main.myPlayer && !Main.dedServ) PatronScene.Tombe(); }
		public override void OnRespawn() { if (Player.whoAmI == Main.myPlayer && !Main.dedServ) PatronScene.Revient(); }
	}

	public class CmdReunion : CommandeSimple { public override string Command => "reunion"; public override string Description => "Monter au siège pendant le combat du Grand Patron"; protected override void Faire(string[] a) => PatronScene.Rejoindre(); }
}
