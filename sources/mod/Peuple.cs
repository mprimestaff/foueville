using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ModLoader;
using TerraVoxel.Rendering;

namespace Foueville
{
	// Les habitants redessinés, dans le même style que le personnage. Le squelette du jeu est gardé, donc ses animations aussi.
	public class Peuple : ModSystem
	{
		private class Modele { public Color[] Teintes; public readonly Dictionary<string, (Vector3 De, Vector3 A, byte C)[]> Os = new(); }
		private static readonly Dictionary<int, Modele> _gens = new();
		private delegate void OrigRanger(object soi);
		public static int Faits, Clignent;
		private const int Large = 64;
		public const string Paupieres = "paupieres";

		public override void Load()
		{
			if (Main.dedServ) return;
			Type t = typeof(TerraVoxel.World.VoxelWorld).Assembly.GetType("TerraVoxel.Rendering.TownFolk");
			if (t == null) return;
			Lire(Mod.GetFileBytes("Peuple.bin"));
			// Le jeu range les os juste après les avoir lus : c'est le bon moment pour les rhabiller.
			Protection.Brancher(t, "Sort", (Action<OrigRanger, object>)((orig, soi) =>
			{
				orig(soi);
				try { if (_gens.TryGetValue((int)Jeu.Lire(soi, "Type"), out Modele m)) Habiller(soi, m); }
				catch (Exception e) { Mod.Logger.Warn("Habitant laissé comme avant : " + e); }
			}));
		}

		public override void Unload() => _gens.Clear();

		private static void Lire(byte[] b)
		{
			using var r = new BinaryReader(new MemoryStream(b));
			for (int n = r.ReadInt32(); n > 0; n--)
			{
				int type = r.ReadInt32();
				var m = new Modele { Teintes = new Color[r.ReadInt32()] };
				for (int i = 0; i < m.Teintes.Length; i++) m.Teintes[i] = new Color(r.ReadByte(), r.ReadByte(), r.ReadByte());
				for (int o = r.ReadInt32(); o > 0; o--)
				{
					string nom = r.ReadString();
					var l = new (Vector3, Vector3, byte)[r.ReadInt32()];
					for (int i = 0; i < l.Length; i++) l[i] = (new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), r.ReadByte());
					m.Os[nom] = l;
				}
				_gens[type] = m;
			}
		}

		private static void Habiller(object lui, Modele m)
		{
			void Mettre(string n, object v) => lui.GetType().GetField(n, Jeu.Tout).SetValue(lui, v);
			var os = (Array)Jeu.Lire(lui, "Bones");
			int connus = 0;
			foreach (object o in os) if (m.Os.ContainsKey((string)Jeu.Lire(o, "Name"))) connus++;
			if (connus != m.Os.Count - (m.Os.ContainsKey(Paupieres) ? 1 : 0)) return; // le jeu a changé son squelette : on garde son modèle
			var image = new Color[Large];
			Array.Copy(m.Teintes, image, m.Teintes.Length);
			float haut = 0f;
			foreach (object o in os)
			{
				var faces = (List<VertexPositionColorTexture>)Jeu.Lire(o, "Faces");
				faces.Clear();
				if (!m.Os.TryGetValue((string)Jeu.Lire(o, "Name"), out var boites)) continue;
				Remplir(faces, boites, ref haut);
			}
			Mettre("Wide", Large); Mettre("High", 1); Mettre("Picture", image); Mettre("Height", haut);
			Faits++;
		}

		private static void Remplir(List<VertexPositionColorTexture> faces, (Vector3 De, Vector3 A, byte C)[] boites, ref float haut)
		{
				foreach (var (de, a, c) in boites)
				{
					Vector3 p = de * 2f, q = a * 2f;
					haut = Math.Max(haut, q.Y);
					var u = new Vector2((c + 0.5f) / Large, 0.5f);
					void F(float ton, Vector3 i, Vector3 j, Vector3 k, Vector3 l)
					{
						var t = new Color(ton, ton, ton);
						foreach (Vector3 v in new[] { i, j, k, l }) faces.Add(new VertexPositionColorTexture(v, t, u));
					}
					F(0.84f, new(q.X, p.Y, q.Z), new(q.X, q.Y, q.Z), new(q.X, q.Y, p.Z), new(q.X, p.Y, p.Z));
					F(0.84f, new(p.X, p.Y, p.Z), new(p.X, q.Y, p.Z), new(p.X, q.Y, q.Z), new(p.X, p.Y, q.Z));
					F(1f, new(p.X, q.Y, q.Z), new(p.X, q.Y, p.Z), new(q.X, q.Y, p.Z), new(q.X, q.Y, q.Z));
					F(0.62f, new(p.X, p.Y, p.Z), new(p.X, p.Y, q.Z), new(q.X, p.Y, q.Z), new(q.X, p.Y, p.Z));
					F(0.93f, new(p.X, p.Y, q.Z), new(p.X, q.Y, q.Z), new(q.X, q.Y, q.Z), new(q.X, p.Y, q.Z));
					F(0.93f, new(q.X, p.Y, p.Z), new(q.X, q.Y, p.Z), new(p.X, q.Y, p.Z), new(p.X, p.Y, p.Z));
				}
		}

		// Un os de plus pour les paupières, accroché à la tête. À faire avant que le jeu fabrique les corps.
		public override void PostSetupContent()
		{
			if (Main.dedServ && Environment.GetEnvironmentVariable("FV_TEST") == null) return;
			try
			{
				typeof(EntityRenderer).GetMethod("FolkOf", Jeu.Tout).Invoke(null, new object[] { 22 });
				if (typeof(EntityRenderer).GetField("s_folk", Jeu.Tout).GetValue(null) is not System.Collections.IDictionary gens) return;
				foreach (object lui in gens.Values)
				{
					if (!_gens.TryGetValue((int)Jeu.Lire(lui, "Type"), out Modele m) || !m.Os.TryGetValue(Paupieres, out var boites) || (int)Jeu.Lire(lui, "Wide") != Large) continue;
					var os = (Array)Jeu.Lire(lui, "Bones");
					int tete = -1;
					for (int i = 0; i < os.Length; i++) if ((string)Jeu.Lire(os.GetValue(i), "Name") == "head") tete = i;
					if (tete < 0) continue;
					Type t = os.GetValue(0).GetType();
					object neuf = Activator.CreateInstance(t, true);
					void Mettre(string n, object v) => t.GetField(n, Jeu.Tout).SetValue(neuf, v);
					Mettre("Name", Paupieres); Mettre("Parent", tete); Mettre("Origin", Jeu.Lire(os.GetValue(tete), "Origin"));
					foreach (string n in new[] { "Turns", "Moved" }) { var a = (Vector3[][])Jeu.Lire(neuf, n); for (int i = 0; i < a.Length; i++) a[i] = new Vector3[1]; }
					float h = 0f;
					Remplir((List<VertexPositionColorTexture>)Jeu.Lire(neuf, "Faces"), boites, ref h);
					var plus = Array.CreateInstance(t, os.Length + 1);
					os.CopyTo(plus, 0);
					plus.SetValue(neuf, os.Length);
					lui.GetType().GetField("Bones", Jeu.Tout).SetValue(lui, plus);
					lui.GetType().GetField("Now", Jeu.Tout).SetValue(lui, new Matrix[plus.Length]);
					Clignent++;
				}
			}
			catch (Exception e) { Mod.Logger.Warn("Paupières : " + e); }
		}
	}
}
