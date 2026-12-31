using System;
using System.Collections.Generic;
using System.Linq;
using Terraria;
using Terraria.ModLoader;
using TerraVoxel.Net;
using TerraVoxel.Net.Game;

namespace Foueville
{
	// Le « clear lag » : sur un serveur, les objets oubliés par terre sont effacés de temps en temps, après deux avertissements.
	public class Menage : ModSystem
	{
		private const int Tous = 15 * 60, Trop = 250, Recent = 60, ApresBoss = 180;
		private static readonly Dictionary<int, int> _vus = new(); // objet -> seconde où on l'a vu la première fois
		private static int _s, _dernier, _prevu = -1, _boss = -ApresBoss;
		private static bool _bossLa;

		public static bool Boss => Main.dedServ ? NetGlue.Server?.Mobs?.Mobs is { BossAbout: not 0 } : Jeu.BossPresent;

		public override void ClearWorld() { _vus.Clear(); (_s, _dernier, _prevu, _boss, _bossLa) = (0, 0, -1, -ApresBoss, false); }

		public override void PostUpdateEverything()
		{
			if (!Main.dedServ || Main.GameUpdateCount % 60 != 0 || NetGlue.Server is not { } coeur) return;
			_s++;
			bool boss = Boss;
			if (boss) _boss = _s;
			if (boss != _bossLa)
			{
				_bossLa = boss;
				Factions.Dire(-1, boss ? "Un boss est là : PvP coupé." : "Le boss n'est plus là : PvP réactivé.", Jeu.Or);
			}
			var la = new HashSet<int>();
			foreach (NetDrop d in coeur.Drops.All) { la.Add(d.Id); _vus.TryAdd(d.Id, _s); }
			foreach (int id in _vus.Keys.Where(i => !la.Contains(i)).ToList()) _vus.Remove(id);
			// Jamais pendant un boss ni juste après : le butin reste à ramasser.
			if (_s - _boss < ApresBoss) { _prevu = -1; return; }
			if (_prevu < 0)
			{
				if (la.Count == 0) { _dernier = Math.Max(_dernier, _s - Tous + 60); return; }
				if (_s - _dernier < Tous - 60 && (la.Count < Trop || _s - _dernier < 120)) return;
				Prevoir(60);
			}
			else if (_prevu - _s == 10) Factions.Dire(-1, "Nettoyage des objets au sol dans 10 secondes !", Jeu.Or);
			else if (_s >= _prevu) Nettoyer(coeur);
		}

		public static void Prevoir(int secondes)
		{
			_prevu = _s + secondes;
			Factions.Dire(-1, $"Nettoyage des objets au sol dans {(secondes >= 60 ? "1 minute" : secondes + " secondes")}. Ramasse ce que tu veux garder.", Jeu.Or);
		}

		private static void Nettoyer(NetServerCore coeur)
		{
			(_prevu, _dernier) = (-1, _s);
			var dire = Jeu.Methode(typeof(NetServerCore), "ToPlayers", typeof(byte[]));
			var mot = Jeu.Methode(typeof(NetServerCore), "DropTakenBytes", typeof(int), typeof(int));
			int n = 0;
			// Ce qui vient de tomber est laissé : quelqu'un est peut-être en train de le ramasser.
			foreach (int id in _vus.Where(v => _s - v.Value >= Recent).Select(v => v.Key).ToList())
			{
				if (!coeur.Drops.Remove(id)) continue;
				dire.Invoke(coeur, new object[] { mot.Invoke(null, new object[] { id, -1 }) });
				_vus.Remove(id);
				n++;
			}
			Factions.Dire(-1, n == 0 ? "Rien à nettoyer." : n == 1 ? "1 objet nettoyé." : $"{n} objets nettoyés.", Jeu.Vert);
			Foueville.Moi.Logger.Info($"Nettoyage : {n} objets");
		}
	}
}
