using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using TerraVoxel.Net;
using TerraVoxel.Net.Game;
using TerraVoxel.Physics;

namespace Foueville
{
	// Le grand soir : le Patron a racheté le village. Ses stagiaires viennent saisir la fontaine, et tout le monde la défend.
	public class Rachat : ModSystem
	{
		private const int Vagues = 6, Solide = 1000;
		public static bool EnCours;
		private static int _vague, _pause, _vie, _naitre, _furie, _chefs, _total, _envoi;
		private static readonly Dictionary<int, bool> _troupe = new(); // vrai : il vise la fontaine

		public override void ClearWorld() { (EnCours, _vague, _pause, _vie, _naitre, _vue) = (false, 0, 0, 0, 0, default); _troupe.Clear(); }

		private static Mobs Betes => Main.netMode == NetmodeID.Server ? NetGlue.Server?.Mobs?.Mobs : Jeu.Pret ? Jeu.G.Mobs : null;
		private static Vector3 Coeur => new(Etat.X + 0.5f, Etat.Sol + 3.5f, Etat.Z + 0.5f);

		// Ce que vise un stagiaire du rachat.
		public static Vector3? But(Mob b) => EnCours && _troupe.TryGetValue(b.Serial, out bool f) && f ? Coeur : null;
		public static bool EstA(Mob b) => EnCours && _troupe.ContainsKey(b.Serial);

		public static string Lancer()
		{
			if (Main.netMode == NetmodeID.MultiplayerClient) return null;
			if (EnCours) return "Le rachat est déjà en cours.";
			if (!Fontaine.Debout) return "Il faut d'abord un village avec sa fontaine.";
			if (Betes is not { } m || m.BossAbout != 0) return "Il y a déjà un boss.";
			if (Proches() == 0) return "Il faut au moins un joueur au village.";
			(EnCours, _vague, _pause, _vie, _naitre, _chefs) = (true, 0, 60 * 14, Solide, 0, 0);
			_troupe.Clear();
			PatronApparition.Annoncer("att0", "att1");
			Factions.Dire(-1, "Le Grand Patron a racheté Foueville ! Tous à la fontaine !", new Color(236, 110, 255), true);
			Partager();
			return null;
		}

		public static string Resume => $"en cours={EnCours} vague={_vague} vie={_vie} troupe={_troupe.Count} dont fontaine={_troupe.Count(t => t.Value)} à naitre={_naitre} chefs={_chefs} pause={_pause}";

		private static int Proches() => CombatDuPatron.Presents().Count(p => p.Debout && Vector3.Distance(p.Pied, Coeur) < 90f);

		public override void PostUpdateEverything()
		{
			if (Main.netMode == NetmodeID.MultiplayerClient || !EnCours || Main.gameMenu) return;
			try { Avancer(); } catch (Exception e) { Foueville.Moi.Logger.Error("Rachat : " + (e.InnerException ?? e)); Finir(null); }
		}

		private static void Avancer()
		{
			if (Betes is not { } m) return;
			if (_pause > 0) { if (--_pause == 0) Suivante(); return; }
			int n = Math.Max(1, Proches());
			if (_naitre > 0 && Main.GameUpdateCount % 20 == 0 && _troupe.Count < 14 + 4 * n) { Naitre(m, Stagiaire.Id, _vague >= 4 && Main.rand.NextBool(3)); _naitre--; }
			if (_chefs > 0 && Main.GameUpdateCount % 90 == 0) { Naitre(m, ChefDeService.Id, false); _chefs--; }
			if (Main.GameUpdateCount % 30 == 0)
			{
				var la = new Dictionary<int, Mob>();
				for (int i = 0; i < m.Count; i++) if (!m[i].Dead) la[m[i].Serial] = m[i];
				foreach (int s in _troupe.Keys.Where(s => !la.ContainsKey(s)).ToList()) _troupe.Remove(s);
				int coups = _troupe.Count(t => t.Value && Vector3.Distance(la[t.Key].Position, Coeur) < 7.5f);
				_vie -= coups * 2;
				if (coups > 0 && _vie < Solide / 2 && _vie + coups * 2 >= Solide / 2) Humeur.Dit("att2", force: true);
				if (_vie <= 0) { Finir(false); return; }
			}
			if (++_envoi >= 30) Partager();
			if (_naitre > 0 || _chefs > 0 || _troupe.Count > 0) return;
			if (_vague >= Vagues) { Finir(true); return; }
			_pause = 60 * 8;
			_vie = Math.Min(Solide, _vie + 120);
			Factions.Dire(-1, $"Vague {_vague} repoussée !", Jeu.Vert, true);
			Partager();
		}

		private static void Suivante()
		{
			_vague++;
			int n = Math.Max(1, Proches());
			_total = _naitre = 5 + 2 * _vague + (2 + _vague / 2) * n;
			_chefs = _vague == 3 ? 1 : _vague == 5 ? 1 + n / 4 : _vague == Vagues ? 2 + n / 3 : 0;
			if (_vague is 3 or 5) Humeur.Dit("att3", force: true);
			Factions.Dire(-1, _vague == Vagues ? "Dernière vague : il envoie tout le monde !" : $"Vague {_vague} sur {Vagues}", new Color(236, 110, 255), true);
			Partager();
		}

		private static void Naitre(Mobs m, int id, bool vite)
		{
			object porte = Main.netMode == NetmodeID.Server ? typeof(NetGlue).GetField("Gate", Jeu.Tout)?.GetValue(null) ?? m : m;
			lock (porte)
			{
				int k = Main.netMode == NetmodeID.Server
					? (int)Jeu.Methode(typeof(TerraVoxel.Core.VoxelGame), "NetServerKindOf", typeof(NetMobServer), typeof(int)).Invoke(null, new object[] { NetGlue.Server.Mobs, id })
					: (int)Jeu.Methode(typeof(TerraVoxel.Core.VoxelGame), "MobKindFor", typeof(int)).Invoke(Jeu.G, new object[] { id });
				float a = Main.rand.NextFloat() * MathF.Tau, r = 40f + Main.rand.NextFloat() * 8f;
				Mob b = m.Spawn(k, Coeur + new Vector3(MathF.Cos(a) * r, 10f + Main.rand.NextFloat() * 8f, MathF.Sin(a) * r));
				if (b == null) return;
				_troupe[b.Serial] = id != ChefDeService.Id && Main.rand.NextFloat() < 0.55f;
				if (vite) Ascenseurs.Exciter(b, 1.5f);
			}
		}

		private static void Finir(bool? gagne)
		{
			EnCours = false;
			if (Betes is { } m) foreach (int s in _troupe.Keys) m.Remove(s);
			_troupe.Clear();
			Partager(gagne == true ? (byte)1 : (byte)0);
			if (gagne == null) return;
			PatronApparition.Annoncer(gagne == true ? "att4" : "att5");
			Factions.Dire(-1, gagne == true ? "Foueville reste à ses habitants ! Le rachat est annulé." : "La fontaine est saisie... Le Grand Patron reviendra. Préparez-vous mieux !", gagne == true ? Jeu.Or : Jeu.Rouge, true);
		}

		private static void Partager(byte prime = 0)
		{
			_envoi = 0;
			int reste = _naitre + _chefs + _troupe.Count;
			if (Main.netMode == NetmodeID.Server) PatronScene.Envoyer(13, p => { p.Write(EnCours); p.Write((byte)_vague); p.Write((short)_vie); p.Write((short)reste); p.Write((short)(_pause / 60)); p.Write(prime); });
			else { _vue = (EnCours, _vague, _vie, reste, _pause / 60); if (prime == 1) Prime(); }
		}

		// ---- Chez le joueur ----

		private static (bool EnCours, int Vague, int Vie, int Reste, int Pause) _vue;

		public static void Lire(BinaryReader r)
		{
			_vue = (r.ReadBoolean(), r.ReadByte(), r.ReadInt16(), r.ReadInt16(), r.ReadInt16());
			if (r.ReadByte() == 1) Prime();
		}

		public static int Musique => !_vue.EnCours || Vector3.Distance(Jeu.Pos, Coeur) > 90f ? 0 : _vue.Vague >= Vagues ? 3 : 2;

		private static void Prime()
		{
			if (!Jeu.Pret || Vector3.Distance(Jeu.Pos, Coeur) > 140f) return;
			MiniCoin.Donner(25, "Le village est sauvé");
			Player j = Main.LocalPlayer;
			int t = Missions.Surprise(out int nb);
			j.QuickSpawnItem(j.GetSource_Misc("Foueville"), t, nb);
			SoundEngine.PlaySound(SoundID.AchievementComplete);
		}

		public static void Peindre(Vector3 oeil, Action<object, int, Matrix, Vector3> dessin) { }

		public static void Ecrire(SpriteBatch sb)
		{
			if (!_vue.EnCours || Vector3.Distance(Jeu.Pos, Coeur) > 200f) return;
			int l = 420, x = Main.screenWidth / 2 - l / 2, y = 70;
			float v = Math.Clamp(_vue.Vie / (float)Solide, 0f, 1f);
			Dessin.Texte(sb, _vue.Pause > 0 ? $"Prochaine vague dans {_vue.Pause} s" : $"Vague {_vue.Vague} sur {Vagues} : encore {_vue.Reste}", Main.screenWidth / 2f, y - 26, new Color(236, 110, 255), 1.1f, 0.5f);
			Dessin.Plein(sb, new Rectangle(x - 3, y - 3, l + 6, 22), Dessin.Bord);
			Dessin.Plein(sb, new Rectangle(x, y, (int)(l * v), 16), Color.Lerp(new Color(236, 68, 90), new Color(55, 213, 252), v));
			Dessin.Texte(sb, $"Fontaine {(int)(v * 100f)} %", Main.screenWidth / 2f, y - 3, Color.White, 0.8f, 0.5f);
		}
	}
}
