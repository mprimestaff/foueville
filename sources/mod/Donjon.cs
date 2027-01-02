using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using TerraVoxel.Net;
using TerraVoxel.Net.Game;
using TerraVoxel.Physics;

namespace Foueville
{
	// Le chef de service : un stagiaire qui a très bien mangé. Il garde la salle du conseil.
	[Autoload(false)]
	public class ChefDeService : ModNPC
	{
		public static int Id = -1;
		public override string Texture => "Foueville/Images/Stagiaire";
		public override LocalizedText DisplayName => Language.GetOrRegister("Mods.Foueville.Patron.ChefDeService", () => "Chef de service");
		public override void SetStaticDefaults() => Main.npcFrameCount[Type] = 1;
		public override void SetDefaults()
		{
			(NPC.width, NPC.height, NPC.lifeMax, NPC.damage, NPC.defense) = (60, 80, 42000, 95, 40);
			(NPC.noGravity, NPC.noTileCollide, NPC.knockBackResist, NPC.aiStyle) = (true, true, 0f, -1);
			(NPC.HitSound, NPC.DeathSound) = (SoundID.NPCHit4, SoundID.NPCDeath14);
		}
	}

	// La tour de MiniCorp, étage par étage. On monte par des ascenseurs de lumière ; chacun s'ouvre quand l'étage est vide.
	public class Ascenseurs : ModSystem
	{
		public static readonly string[] Noms = { "L'accueil", "L'open space", "La machine à café", "La comptabilité", "La salle du conseil" };
		private const float Large = 14f;

		// ---- Chez l'hôte ----

		private class Etat_ { public bool Commence, Fini; public int Vague, Attente; public readonly List<int> Serie = new(); }
		private static readonly Etat_[] _etages = { new(), new(), new(), new(), new() };
		private static int _vide, _envoi;
		private static readonly Dictionary<int, float> _furie = new(); // les stagiaires sous caféine

		public static bool EstA(Mob b) { foreach (Etat_ e in _etages) if (e.Serie.Contains(b.Serial)) return true; return false; }
		// Personne ne traverse le plancher, ni les murs de la tour.
		public static void Garder(Mob b)
		{
			for (int n = 0; n < 5; n++)
			{
				if (!_etages[n].Serie.Contains(b.Serial)) continue;
				Vector3 c = Siege.Etage(n), d = b.Position - c;
				float y = Math.Clamp(d.Y, 0.1f, n == 4 ? 4.2f : 2.8f);
				d.Y = 0f;
				if (d.Length() > 17.4f) d = Vector3.Normalize(d) * 17.4f;
				b.Position = c + d + Vector3.Up * y;
				return;
			}
		}

		public static float Vite(Mob b) => _furie.GetValueOrDefault(b.Serial, 1f);

		public static void Exciter(Mob b, float vite) => _furie[b.Serial] = vite;

		public override void ClearWorld() { Vider_(); _restes = new int[5]; (_finis, _ici, _charge, _noir) = (0, -1, 0f, 0f); _arme = false; }
		private static void Vider_() { foreach (Etat_ e in _etages) { (e.Commence, e.Fini, e.Vague, e.Attente) = (false, false, 0, 0); e.Serie.Clear(); } _furie.Clear(); _vide = 0; }

		private static Mobs Betes => Main.netMode == NetmodeID.Server ? NetGlue.Server?.Mobs?.Mobs : Jeu.Pret ? Jeu.G.Mobs : null;

		private static void Gerer()
		{
			if (!Siege.Debout || Main.GameUpdateCount % 15 != 0 || Betes is not { } m) return;
			var la = CombatDuPatron.Presents().Where(p => p.Debout).Select(p => Siege.EtageDe(p.Pied)).ToList();
			if (la.All(n => n < 0))
			{
				if (_etages.Any(e => e.Commence) && (_vide += 15) > 60 * 90) { foreach (Etat_ e in _etages) foreach (int s in e.Serie) m.Remove(s); Vider_(); Partager(); }
				return;
			}
			_vide = 0;
			bool change = false;
			for (int n = 0; n < 5; n++)
			{
				Etat_ e = _etages[n];
				int nb = la.Count(x => x == n);
				if (nb > 0 && !e.Commence) { (e.Commence, e.Attente) = (true, 10); change = true; if (n is 0 or 2 or 3) Parler("don" + n); }
				if (!e.Commence || e.Fini) continue;
				int avant = e.Serie.Count;
				e.Serie.RemoveAll(s => !Vivant(m, s));
				change |= avant != e.Serie.Count;
				if (e.Serie.Count > 0) continue;
				if (e.Attente > 0) { e.Attente--; continue; }
				if (e.Vague < Vagues(n)) { Vague(m, n, e.Vague++, Math.Max(1, nb)); e.Attente = 4; change = true; continue; }
				e.Fini = change = true;
				if (n == 1) Parler("don1"); else if (n == 4) Parler("don4");
				Gagne(n);
			}
			if (change || (_envoi += 15) > 300) Partager();
		}

		public static string Resume => string.Join(" | ", _etages.Select((e, i) => $"{i}:{(e.Fini ? "fini" : e.Commence ? "en cours" : "-")} vague {e.Vague} reste {e.Serie.Count}")) + (Betes is { } m ? " positions " + string.Join(" ", Enumerable.Range(0, m.Count).Where(i => EstA(m[i])).Take(8).Select(i => $"{(m[i].Position - Siege.Etage(0)).ToString()}")) : "");

		private static bool Vivant(Mobs m, int serie) { for (int i = 0; i < m.Count; i++) if (m[i].Serial == serie) return !m[i].Dead; return false; }
		private static int Vagues(int n) => n switch { 0 => 1, 1 => 3, 2 => 2, 3 => 3, _ => 1 };

		private static void Vague(Mobs m, int n, int v, int nb)
		{
			Vector3 c = Siege.Etage(n);
			object porte = Main.netMode == NetmodeID.Server ? typeof(NetGlue).GetField("Gate", Jeu.Tout)?.GetValue(null) ?? m : m;
			lock (porte)
			{
				void Poser(int id, int combien, float vite = 1f)
				{
					int k;
					if (Main.netMode == NetmodeID.Server) k = (int)Jeu.Methode(typeof(TerraVoxel.Core.VoxelGame), "NetServerKindOf", typeof(NetMobServer), typeof(int)).Invoke(null, new object[] { NetGlue.Server.Mobs, id });
					else k = (int)Jeu.Methode(typeof(TerraVoxel.Core.VoxelGame), "MobKindFor", typeof(int)).Invoke(Jeu.G, new object[] { id });
					for (int i = 0; i < combien; i++)
					{
						float a = (i + Main.rand.NextFloat() * 0.5f) * MathF.Tau / combien, r = combien == 1 ? 0f : 8f + Main.rand.NextFloat() * 5f;
						Mob b = m.Spawn(k, c + new Vector3(MathF.Cos(a) * r, 0.4f, MathF.Sin(a) * r * 0.7f));
						if (b == null) continue;
						_etages[n].Serie.Add(b.Serial);
						if (vite != 1f) _furie[b.Serial] = vite;
					}
				}
				switch (n)
				{
					case 0: Poser(Stagiaire.Id, 3 + 2 * nb); break;
					case 1: Poser(Stagiaire.Id, 3 + v + nb); break;
					case 2: Poser(Stagiaire.Id, 4 + 2 * nb, 1.6f); break; // ils ont trouvé la machine à café
					case 3: if (v == 1) Poser(NPCID.Mimic, 1 + nb / 2); else Poser(Stagiaire.Id, 4 + nb); break; // les coffres-forts mordent
					default: Poser(ChefDeService.Id, 1); Poser(Stagiaire.Id, 1 + nb); break;
				}
			}
		}

		private static void Parler(string cle) => Humeur.Dit(cle, force: true, silence: 60);

		private static void Partager()
		{
			_envoi = 0;
			byte finis = 0;
			for (int i = 0; i < 5; i++) if (_etages[i].Fini) finis |= (byte)(1 << i);
			int[] restes = _etages.Select(e => !e.Commence || e.Fini ? 0 : e.Serie.Count).ToArray();
			if (Main.netMode == NetmodeID.Server) PatronScene.Envoyer(10, p => { p.Write(finis); foreach (int r in restes) p.Write((byte)Math.Min(255, r)); });
			else (_finis, _restes) = (finis, restes);
		}

		private static void Gagne(int n)
		{
			if (Main.netMode == NetmodeID.Server) PatronScene.Envoyer(11, p => p.Write((byte)n));
			else Recevoir(n);
		}

		// ---- Chez le joueur ----

		private static byte _finis;
		private static int[] _restes = new int[5];
		private static int _ici = -1, _vers = -1, _jour = -1, _payes;
		private static float _charge, _noir;
		private static bool _arme;
		private static object _anneau, _rayon;
		public static void Vider() => (_anneau, _rayon) = (null, null);

		public static void Lire(BinaryReader r) { _finis = r.ReadByte(); var l = new int[5]; for (int i = 0; i < 5; i++) l[i] = r.ReadByte(); _restes = l; }

		public static void Recevoir(int n)
		{
			if (!Jeu.Pret || Siege.EtageDe(Jeu.Pos) < 0) return;
			int jour = DateTime.Now.DayOfYear;
			if (_jour != jour) (_jour, _payes) = (jour, 0);
			bool neuf = (_payes & 1 << n) == 0; // une vraie paie par étage et par jour
			_payes |= 1 << n;
			MiniCoin.Donner(neuf ? n == 4 ? 12 : 3 : n == 4 ? 3 : 1, $"{Noms[n]} est vide");
			SoundEngine.PlaySound(SoundID.Item4);
			Ecran.Annoncer(n == 4 ? "La tour est à vous. Le toit est ouvert." : "L'ascenseur est ouvert !");
			if (n != 4 || !neuf) return;
			Player j = Main.LocalPlayer;
			int[] lot = { ModContent.ItemType<BadgeMiniCorp>(), ModContent.ItemType<Agrafeuse>(), ModContent.ItemType<Tampon>(), ItemID.LunarBar, ItemID.LunarBar, ItemID.PlatinumCoin };
			int t = Main.rand.Next(lot);
			j.QuickSpawnItem(j.GetSource_Misc("Foueville"), t, t == ItemID.LunarBar ? 8 : t == ItemID.PlatinumCoin ? 3 : 1);
		}

		public static Vector3 AuVillage => new(Etat.X + 30.5f, Etat.Sol + 1f, Etat.Z + 0.5f);

		// Tous les ascenseurs : où ils sont, où ils mènent, s'ils marchent.
		private static IEnumerable<(Vector3 Ou, Vector3 Vers, bool Ouvert, string Mot)> Tous()
		{
			if (!Siege.Debout) yield break;
			Vector3 E(int n, float s) => Siege.Etage(n) + new Vector3(0f, 0f, Large * s);
			yield return (AuVillage, E(0, -1f), true, "Siège de MiniCorp");
			for (int n = 0; n < 5; n++)
			{
				yield return (E(n, -1f), n == 0 ? AuVillage + new Vector3(-3f, 0f, 0f) : E(n - 1, 1f), true, n == 0 ? "Retour au village" : Noms[n - 1]);
				bool ouvert = (_finis & 1 << n) != 0;
				yield return (E(n, 1f), n == 4 ? Siege.Centre + new Vector3(0f, 0f, -23f) : E(n + 1, -1f), ouvert, !ouvert ? _restes[n] > 0 ? $"Fermé : encore {_restes[n]}" : "Fermé" : n == 4 ? "Le toit" : Noms[n + 1]);
			}
			if (CombatDuPatron.AreneVue == 0 || CombatDuPatron.LePatron() == null) yield return (Siege.Centre + new Vector3(0f, 0f, -31f), AuVillage + new Vector3(-3f, 0f, 0f), true, "Retour au village");
		}

		public override void PostUpdateEverything()
		{
			if (Main.netMode != NetmodeID.MultiplayerClient && !Main.gameMenu)
				try { Gerer(); } catch (Exception e) { if (_panne++ < 3) Foueville.Moi.Logger.Error("Donjon : " + (e.InnerException ?? e)); }
			if (Main.dedServ || !Jeu.Pret) return;
			_noir = Math.Max(0f, _noir - 0.025f);
			int ici = Siege.EtageDe(Jeu.Pos);
			if (ici != _ici && ici >= 0) Ecran.Annoncer($"Étage {ici + 1} : {Noms[ici]}");
			_ici = ici;
			if (Main.LocalPlayer.dead) { _charge = 0f; return; }
			bool sur = false;
			foreach (var (ou, vers, ouvert, _) in Tous())
			{
				Vector3 d = Jeu.Pos - ou;
				if (d.X * d.X + d.Z * d.Z > 1.5f * 1.5f || MathF.Abs(d.Y) > 2f) continue;
				sur = true;
				if (!_arme || !ouvert) break;
				_charge += 1f / 55f;
				if (_charge < 1f) break;
				(_charge, _noir, _arme) = (0f, 1.25f, false);
				Jeu.Aller(vers);
				Jeu.G.Player.Yaw = vers.Y > Etat.Sol + 20f ? MathF.PI : -MathF.PI / 2f;
				SoundEngine.PlaySound(SoundID.Item6);
				break;
			}
			if (!sur) (_arme, _charge) = (true, 0f);
		}
		private static int _panne;

		public static void Peindre(Vector3 oeil, Action<object, int, Matrix, Vector3> dessin)
		{
			if (!Siege.Debout || !Jeu.Pret && !Main.dedServ) return;
			_anneau ??= Vie.Corps(PatronDessin.Cercle(), 2f, new(55, 213, 252), new(236, 68, 255));
			_rayon ??= Vie.Corps(PatronDessin.Cube1(), 2f, new(55, 213, 252), new(55, 213, 252));
			float h = Main.GlobalTimeWrappedHourly;
			foreach (var (ou, _, ouvert, _) in Tous())
			{
				Vector3 p = ou - oeil;
				if (p.LengthSquared() > 130f * 130f) continue;
				float v = ouvert ? 0.85f + 0.15f * MathF.Sin(h * 4f) : 0.22f;
				for (int i = 0; i < (ouvert ? 3 : 1); i++)
				{
					float z = ouvert ? (h * 0.5f + i / 3f) % 1f : 0f;
					dessin(_anneau, 0, Matrix.CreateScale(1.5f - z * 0.5f, 1f, 1.5f - z * 0.5f) * Matrix.CreateRotationY(h + i) * Matrix.CreateTranslation(p + Vector3.Up * (0.08f + z * 2.6f)), Vector3.One * v * (1f - z * 0.7f));
				}
			}
			Vector3 f = AuVillage - oeil; // on le voit de loin
			if (f.LengthSquared() < 220f * 220f) dessin(_rayon, 0, Matrix.CreateScale(0.10f, 60f, 0.10f) * Matrix.CreateRotationY(h) * Matrix.CreateTranslation(f + Vector3.Up * 30f), Vector3.One * 0.8f);
		}

		public static void Ecrire(SpriteBatch sb)
		{
			if (!Siege.Debout) return;
			if (_noir > 0f) Dessin.Plein(sb, new Rectangle(0, 0, Main.screenWidth + 2, Main.screenHeight + 2), Color.Black * Math.Min(1f, _noir));
			foreach (var (ou, _, ouvert, mot) in Tous())
			{
				float d = Vector3.Distance(Jeu.Pos, ou);
				if (d > 24f || MathF.Abs(Jeu.Pos.Y - ou.Y) > 5f || Confort.VersEcran(ou + Vector3.Up * 2.6f) is not { } e) continue;
				Dessin.Texte(sb, mot, e.X, e.Y, ouvert ? new Color(120, 230, 255) : new Color(255, 150, 140), 1f, 0.5f);
			}
			if (_charge > 0f)
			{
				var r = new Rectangle(Main.screenWidth / 2 - 90, (int)(Main.screenHeight * 0.62f), 180, 12);
				Dessin.Plein(sb, r, Dessin.Bord);
				Dessin.Plein(sb, new Rectangle(r.X + 2, r.Y + 2, (int)(176 * _charge), 8), new Color(55, 213, 252));
			}
			if (_ici >= 0 && _restes[_ici] > 0) Dessin.Texte(sb, $"Encore {_restes[_ici]} à renvoyer", Main.screenWidth / 2f, 92f, new Color(236, 110, 255), 1.1f, 0.5f);
		}
	}
}
