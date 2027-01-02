using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace Foueville
{
	// État du monde Foueville : zone du spawn, event ouvert ou non, boss déjà fêtés. Enregistré avec le monde et envoyé aux joueurs.
	public class Etat : ModSystem
	{
		public static int X, Z, Sol, Rayon;
		public static bool Fonde, EventOuvert, BossVerrouilles, PatronBattu;
		public static readonly List<string> Batis = new();

		public static bool ZoneExiste => Rayon > 0;
		public static bool Contient(int x, int z) => ZoneExiste && Math.Abs(x - X) <= Rayon && Math.Abs(z - Z) <= Rayon;

		// Le village est protégé, pas la mine en dessous : on peut creuser à partir de quelques blocs sous le sol.
		public const int Dessous = 4;
		public static bool Protege(int x, int y, int z) => Contient(x, z) && y > Sol - Dessous || Siege.Contient(x, y, z);

		// Les réglages du monde sont réservés à celui qui héberge.
		public static bool Chef => Main.netMode == NetmodeID.SinglePlayer || Main.dedServ || Main.countsAsHostForGameplay[Main.myPlayer];

		public override void ClearWorld()
		{
			X = Z = Sol = Rayon = 0;
			Fonde = EventOuvert = BossVerrouilles = PatronBattu = false;
			Batis.Clear();
		}

		public override void SaveWorldData(TagCompound t)
		{
			if (!ZoneExiste && !BossVerrouilles && !PatronBattu)
				return;
			t["zone"] = new[] { X, Z, Sol, Rayon };
			t["fonde"] = Fonde;
			t["event"] = EventOuvert;
			t["verrou"] = BossVerrouilles;
			t["patron"] = PatronBattu;
			t["batis"] = Batis.ToList();
		}

		public override void LoadWorldData(TagCompound t)
		{
			PatronBattu = t.GetBool("patron");
			if (!t.TryGet("zone", out int[] z) || z.Length != 4)
				return;
			(X, Z, Sol, Rayon) = (z[0], z[1], z[2], z[3]);
			Fonde = t.GetBool("fonde");
			EventOuvert = t.GetBool("event");
			BossVerrouilles = t.GetBool("verrou");
			Batis.AddRange(t.GetList<string>("batis"));
		}

		public override void NetSend(BinaryWriter w) => Ecrire(w);
		public override void NetReceive(BinaryReader r) => LireDe(r);

		private static void Ecrire(BinaryWriter w)
		{
			w.Write(X); w.Write(Z); w.Write(Sol); w.Write(Rayon);
			w.Write(Fonde); w.Write(EventOuvert); w.Write(BossVerrouilles); w.Write(PatronBattu);
			w.Write((byte)Batis.Count);
			foreach (string b in Batis)
				w.Write(b);
		}

		private static void LireDe(BinaryReader r)
		{
			X = r.ReadInt32(); Z = r.ReadInt32(); Sol = r.ReadInt32(); Rayon = r.ReadInt32();
			Fonde = r.ReadBoolean(); EventOuvert = r.ReadBoolean(); BossVerrouilles = r.ReadBoolean(); PatronBattu = r.ReadBoolean();
			Batis.Clear();
			for (int n = r.ReadByte(); n > 0; n--)
				Batis.Add(r.ReadString());
		}

		public static void Partager()
		{
			if (Main.netMode == NetmodeID.MultiplayerClient)
			{
				ModPacket p = Foueville.Moi.GetPacket();
				p.Write((byte)1);
				Ecrire(p);
				p.Send();
			}
			else if (Main.netMode == NetmodeID.Server)
				NetMessage.SendData(MessageID.WorldData);
		}

		public static void Recevoir(BinaryReader r, int de)
		{
			if (Main.netMode != NetmodeID.Server || !Main.countsAsHostForGameplay[de])
			{
				// On lit quand même pour ne pas décaler les données, puis on remet l'état d'avant.
				using var m = new MemoryStream();
				Ecrire(new BinaryWriter(m));
				LireDe(r);
				m.Position = 0;
				LireDe(new BinaryReader(m));
				return;
			}
			LireDe(r);
			NetMessage.SendData(MessageID.WorldData);
		}
	}
}
