using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using TerraVoxel.Net.Game;

namespace Foueville
{
	// Réseau : 3D Terraria envoie chaque petite nouvelle dans son propre paquet, et la position de chacun à tout le monde vingt fois par seconde.
	// Ici le serveur réunit tout ce qu'il dit à un joueur pendant un instant, le comprime, et ne répète ni ce qui n'a pas bougé ni ce qui est loin.
	public class Lots : ModSystem
	{
		private const byte Sorte = 16, Position = 10;
		private delegate void OrigEnvoi(int a, byte[] m);

		private class File_
		{
			public readonly MemoryStream S = new();
			public int N;
			public byte[] Seul;
			public bool Vite; // autre chose que des positions : part tout de suite
		}

		private class Etat_ { public ulong Trace; public uint Quand; public byte[] Attend; }

		public static bool Actif = true;
		private static readonly object _verrou = new();
		private static readonly Dictionary<int, File_> _files = new();
		private static readonly Dictionary<(int A, int Qui), Etat_> _dits = new();
		private static readonly Dictionary<int, Vector3> _ou = new();
		private static OrigEnvoi _brut;
		private static uint _tic;
		private static byte[] _tampon = new byte[4096];
		public static long Avant, Apres, Tus;

		public override void Load()
		{
			if (!Main.dedServ) return;
			Protection.Brancher(typeof(NetGlue), "Send", (Action<OrigEnvoi, int, byte[]>)((orig, a, m) =>
			{
				_brut = orig;
				if (!Actif || a < 0 || m == null || m.Length == 0) { orig(a, m); return; }
				lock (_verrou) Prendre(a, m);
			}), typeof(int), typeof(byte[]));
		}

		public override void OnWorldUnload() { lock (_verrou) { _files.Clear(); _dits.Clear(); _ou.Clear(); _tic = 0; } }

		private static void Prendre(int a, byte[] m)
		{
			if (m[0] == Position && m.Length >= 21)
			{
				int qui = BitConverter.ToInt32(m, 1);
				_ou[qui] = new Vector3(BitConverter.ToSingle(m, 9), BitConverter.ToSingle(m, 13), BitConverter.ToSingle(m, 17));
				if (!_dits.TryGetValue((a, qui), out Etat_ e)) _dits[(a, qui)] = e = new Etat_();
				ulong t = Trace(m);
				if (e.Quand != 0 && _tic - e.Quand < Delai(a, qui, t == e.Trace)) { e.Attend = m; Tus++; return; }
				(e.Trace, e.Quand, e.Attend) = (t, Math.Max(1, _tic), null);
			}
			Ranger(a, m);
		}

		// Combien d'instants (1/60 s) attendre avant de redire où est quelqu'un.
		private static uint Delai(int a, int qui, bool pareil)
		{
			if (pareil) return 50; // immobile : une fois par seconde suffit, pour dire qu'il est toujours là
			if (!_ou.TryGetValue(a, out Vector3 p) || !_ou.TryGetValue(qui, out Vector3 q)) return 0;
			float d = Vector3.DistanceSquared(p, q);
			return d > 200f * 200f ? 30u : d > 100f * 100f ? 12u : d > 48f * 48f ? 5u : 0u;
		}

		// Tout sauf le numéro d'ordre, qui change à chaque fois.
		private static ulong Trace(byte[] m)
		{
			ulong k = 1469598103934665603UL;
			for (int i = 9; i < m.Length; i++) k = (k ^ m[i]) * 1099511628211UL;
			return k;
		}

		private static void Ranger(int a, byte[] m)
		{
			if (!_files.TryGetValue(a, out File_ f)) _files[a] = f = new File_();
			if (m.Length > 6000) // un morceau de monde : déjà gros, il part seul, après ce qui attendait
			{
				Partir(a, f);
				_brut(a, m);
				return;
			}
			if (f.S.Length + m.Length > 30000) Partir(a, f);
			f.S.Write(BitConverter.GetBytes(m.Length));
			f.S.Write(m);
			f.Seul = ++f.N == 1 ? m : null;
			f.Vite |= m[0] != Position;
		}

		private static void Partir(int a, File_ f)
		{
			if (f.N == 0) return;
			int l = (int)f.S.Length;
			Avant += l + f.N * 4;
			if (f.N == 1 && l < 160) { _brut(a, f.Seul); Apres += l + 4; }
			else
			{
				byte[] d = f.S.GetBuffer();
				int max = BrotliEncoder.GetMaxCompressedLength(l);
				if (_tampon.Length < max) _tampon = new byte[max * 2];
				int n = l;
				bool serre = l >= 160 && BrotliEncoder.TryCompress(d.AsSpan(0, l), _tampon, out n, 1, 16) && n < l - 8;
				if (!serre) n = l;
				ModPacket p = Foueville.Moi.GetPacket(n + 8);
				p.Write(Sorte); p.Write(serre); p.Write((ushort)l); p.Write((ushort)n);
				p.Write(serre ? _tampon : d, 0, n);
				p.Send(a);
				Apres += n + 9;
			}
			f.S.SetLength(0);
			(f.N, f.Seul, f.Vite) = (0, null, false);
		}

		public override void PostUpdateEverything()
		{
			if (!Main.dedServ || _brut == null) return;
			lock (_verrou)
			{
				_tic++;
				foreach (var ((a, qui), e) in _dits)
				{
					if (e.Attend == null) continue;
					ulong t = Trace(e.Attend);
					if (_tic - e.Quand < Delai(a, qui, t == e.Trace)) continue;
					byte[] m = e.Attend;
					(e.Trace, e.Quand, e.Attend) = (t, _tic, null);
					Ranger(a, m);
				}
				foreach (var (a, f) in _files)
				{
					if (f.N == 0 || !f.Vite && (_tic & 1) == 1) continue; // les positions partent un instant sur deux
					if (Netplay.Clients[a]?.IsConnected() == true) Partir(a, f);
					else { f.S.SetLength(0); (f.N, f.Seul, f.Vite) = (0, null, false); }
				}
				if (_tic % 600 == 0) // les partis
				{
					var vieux = new List<(int, int)>();
					foreach (var k in _dits.Keys) if (!Main.player[k.A].active || k.Qui < Main.maxPlayers && !Main.player[k.Qui].active) vieux.Add(k);
					foreach (var k in vieux) _dits.Remove(k);
				}
			}
		}

		public static void Recevoir(BinaryReader r)
		{
			bool serre = r.ReadBoolean();
			int l = r.ReadUInt16(), n = r.ReadUInt16();
			byte[] d = r.ReadBytes(n);
			if (Main.netMode != Terraria.ID.NetmodeID.MultiplayerClient) return;
			if (serre)
			{
				var o = new byte[l];
				if (!BrotliDecoder.TryDecompress(d, o, out int lu) || lu != l) { Foueville.Moi.Logger.Warn("Lot illisible"); return; }
				d = o;
			}
			using var s = new BinaryReader(new MemoryStream(d));
			while (s.BaseStream.Position < d.Length) NetGlue.Handle(s, 256);
		}

		// Banc d'essai : relit un lot comme le ferait un joueur, et compte ses messages.
		public static int Relire(BinaryReader r)
		{
			bool serre = r.ReadBoolean();
			int l = r.ReadUInt16(), n = r.ReadUInt16(), c = 0;
			byte[] d = r.ReadBytes(n), o = new byte[l];
			if (serre) { if (!BrotliDecoder.TryDecompress(d, o, out int lu) || lu != l) return -1; } else o = d;
			int p = 0;
			while (p + 4 <= o.Length) { int t = BitConverter.ToInt32(o, p); if (t <= 0 || p + 4 + t > o.Length) return -1; p += 4 + t; c++; }
			return p == o.Length ? c : -1;
		}
	}
}
