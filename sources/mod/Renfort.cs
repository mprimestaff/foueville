using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using TerraVoxel.Net.Game;
using TerraVoxel.Physics;

namespace Foueville
{
	// Les boss s'adaptent au groupe : seul, ils sont un peu plus durs que d'origine ; à dix, c'est un combat de dix.
	public class Renfort : ModSystem
	{
		internal static readonly HashSet<int> Corps = new()
		{
			4, 13, 14, 15, 35, 36, 50, 113, 114, 125, 126, 127, 128, 129, 130, 131, 134, 135, 136, 222, 245, 246, 247, 248, 249, 262, 263, 264, 266, 267, 370, 396, 397, 398, 439, 636, 657, 668
		};
		private static readonly FieldInfo Sortes = typeof(Mobs).GetField("_kinds", Jeu.Tout);
		private static readonly Dictionary<int, (int vie, int degats, int tir)> _base = new();
		private static uint _quand;
		public static int Joueurs { get; private set; }

		public static float Vie(int n) => n <= 0 ? 1f : 1.5f + 0.55f * (Math.Min(n, 20) - 1);
		public static float Force(int n) => n <= 0 ? 1f : 1.15f + 0.03f * (Math.Min(n, 20) - 1);

		public override void ClearWorld() { Joueurs = 0; _base.Clear(); }

		// Juste avant l'arrivée du boss : on compte les joueurs assez près pour se battre.
		public static void Preparer(Mobs m, Vector3 la)
		{
			if (m.BossAbout != 0 || Main.netMode == NetmodeID.MultiplayerClient || _quand == Main.GameUpdateCount) return;
			_quand = Main.GameUpdateCount;
			int n = Main.netMode == NetmodeID.Server ? Math.Max(1, m.Players.Count(p => Vector3.Distance(p, la) < 250f)) : 1;
			Regler(m, n);
			if (Main.netMode != NetmodeID.Server) return;
			ModPacket p2 = Foueville.Moi.GetPacket();
			p2.Write((byte)15); p2.Write((byte)n);
			p2.Send();
			if (n > 1) Factions.Dire(-1, $"Boss renforcé pour {n} joueurs !", Jeu.Or);
		}

		public static void Recevoir(BinaryReader r) { int n = r.ReadByte(); if (Main.netMode == NetmodeID.MultiplayerClient && Jeu.Pret) Regler(Jeu.G.Mobs, n); }

		private static void Regler(Mobs m, int n)
		{
			Joueurs = n;
			var l = (List<MobKind>)Sortes.GetValue(m);
			for (int i = 0; i < l.Count; i++) if (Corps.Contains(l[i].Id)) l[i] = Appliquer(l[i]);
		}

		// Sert aussi aux morceaux de boss inscrits plus tard, pendant le combat.
		public static MobKind Appliquer(MobKind k)
		{
			if (!Corps.Contains(k.Id)) return k;
			if (!_base.TryGetValue(k.Id, out var b)) _base[k.Id] = b = (k.Life, k.Damage, k.ShotDamage);
			(k.Life, k.Damage, k.ShotDamage) = ((int)Math.Min(20000000, b.vie * (double)Vie(Joueurs) * (k.Id == Patron.Id && Etat.PatronBattu ? 1.4 : 1.0)), (int)(b.degats * Force(Joueurs)), (int)(b.tir * Force(Joueurs)));
			return k;
		}
	}
}
