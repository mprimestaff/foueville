using Terraria.ID;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Physics;
using TerraVoxel.Rendering;
using TerraVoxel.World;

namespace Foueville
{
	// Montures, familiers et créatures sculptés à la main (pavés articulés), à la place des dessins gonflés du mod 3D.
	// Chaque bête est posée en direct, image par image, puis envoyée à la carte graphique : pas d'images d'animation figées.
	public class Sculptures : ModSystem
	{
		internal enum Piece : byte { Autre, Tete, Bras, Coude, Jambe, Genou, Avant, Arriere, Jarret, Aile, Queue, Queue2, Cape, Croc, Dard, Elytre, Robe, Langue, Machoire, MachoireHaut, MachoireBas, Nerf, Roue, Couronne, Lame, Vrille, Helice, Avale, Ruban, Pendue }

		internal class Modele
		{
			public string Nom, Allure;
			public float Echelle, Haut, Rayon;
			public byte[] Pixels;
			public int L, H, N;
			public Piece[] Sorte; public sbyte[] Parent; public float[] Cote; public int[] Rang; public Vector3[] Pivot;
			public sbyte[] G; public Vector3[] P, Norm; public Vector2[] T;
			public Texture2D Texture;
			public string[] Noms;
			public object Fixe; // modèle rangé une fois pour toutes dans la carte graphique, une tranche par pièce
			public VertexBuffer Sommets;
			public int[] Tranches;
			public bool Lourd => N > 700 || Qui > 0;
			public bool Vole => Allure == "vole";
			public bool Flotte => Allure == "flotte";
			public int Qui; // les boss ont leurs propres manières
			public bool Quatre, Insecte, APattes, Poste, PosteFlotte;

			public Texture2D Image()
			{
				if (Texture == null || Texture.IsDisposed)
				{
					Texture = new Texture2D(Main.instance.GraphicsDevice, L, H);
					byte[] p = Pixels;
					if (Noms.Contains("gel")) // le jeu attend des couleurs déjà multipliées par leur transparence, sinon la gelée et le verre sont trop clairs
					{
						p = (byte[])Pixels.Clone();
						for (int i = 0; i < p.Length; i += 4)
							if (p[i + 3] < 255) for (int k = 0; k < 3; k++) p[i + k] = (byte)(p[i + k] * p[i + 3] / 255);
					}
					Texture.SetData(p);
				}
				return Texture;
			}
		}

		private static byte[] _fichier;
		private static readonly Dictionary<(char, int), int> _ou = new();
		private static readonly Dictionary<int, Modele> _lus = new();
		private static Type _corps;
		private static Vector3 _oeil;
		private static uint _image;
		public static int Remplaces, Poses;
		public static string Defaut;
		public static double Temps;

		private class Lien { public Modele M; public Modele Deux; public int Seuil, Type; public bool Milieu, Familier, Mechant; }
		private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Lien> Table = new();

		private delegate object OrigBloc(object soi, NPC n, in MobKind k, bool autre, bool loin);
		private delegate object HookBloc(OrigBloc orig, object soi, NPC n, in MobKind k, bool autre, bool loin);
		private delegate object OrigFamilier(object soi, int type, bool debout);
		private delegate void OrigCorps(object soi, object m, int image, Matrix place, Vector3 couleur, float opacite);
		private delegate void OrigDessin(object soi, Mobs mobs, Shots tirs, PlayerBody.Pose moi, VoxelWorld w, Vector3 oeil, Vector3 main, Matrix vue, Matrix proj, Vector3 d, Vector3 f, float f0, float f1);
		private delegate void HookDessin(OrigDessin orig, object soi, Mobs mobs, Shots tirs, PlayerBody.Pose moi, VoxelWorld w, Vector3 oeil, Vector3 main, Matrix vue, Matrix proj, Vector3 d, Vector3 f, float f0, float f1);
		private delegate bool OrigMonture(VoxelGame g, Player j, bool moi);
		private delegate void OrigPoser(VoxelGame g, Player j, object nb, PlayerBody.Pose pose, bool bouge, float leve);

		public override void Load()
		{
			if (Main.dedServ)
				return;
			Indexer(Mod);
			_corps = typeof(EntityRenderer).GetNestedType("BodyModel", BindingFlags.NonPublic);
			Protection.Brancher(typeof(EntityRenderer), "Draw", (HookDessin)Dessin, typeof(Mobs), typeof(Shots), typeof(PlayerBody.Pose), typeof(VoxelWorld), typeof(Vector3), typeof(Vector3), typeof(Matrix), typeof(Matrix), typeof(Vector3), typeof(Vector3), typeof(float), typeof(float));
			Protection.Brancher(typeof(EntityRenderer), "BlockOf", (HookBloc)Bloc, typeof(NPC), typeof(MobKind).MakeByRefType(), typeof(bool), typeof(bool));
			Protection.Brancher(typeof(EntityRenderer), "MinionModelOf", (Func<OrigFamilier, object, int, bool, object>)Familier, typeof(int), typeof(bool));
			Protection.Brancher(typeof(EntityRenderer), "DrawBody", (Action<OrigCorps, object, object, int, Matrix, Vector3, float>)Corps, _corps, typeof(int), typeof(Matrix), typeof(Vector3), typeof(float));
			Protection.Brancher(typeof(MinionBridge), "Describe", (Func<OrigDecrire, int, int, Func<int, int>, MinionKind>)Decrire, typeof(int), typeof(int), typeof(Func<int, int>));
			_dessiner = typeof(EntityRenderer).GetMethod("DrawBody", Jeu.Tout, null, new[] { _corps, typeof(int), typeof(Matrix), typeof(Vector3), typeof(float) }, null);
			Protection.Brancher(typeof(EntityRenderer), "DrawMinionParts", (HookPoste)Poste, typeof(Minions), typeof(Minion), typeof(MinionKind).MakeByRefType(), typeof(Projectile), typeof(Texture2D), typeof(int), typeof(int), typeof(float), typeof(Vector3), typeof(bool), typeof(Vector3), typeof(float));
			Protection.Brancher(typeof(VoxelGame), "ShowRideModel", (Func<OrigMonture, VoxelGame, Player, bool, bool>)Monture, typeof(Player), typeof(bool));
			Protection.Brancher(typeof(VoxelGame), "PutMateRide", (Action<OrigPoser, VoxelGame, Player, object, PlayerBody.Pose, bool, float>)MontureDe, typeof(Player), typeof(VoxelGame).GetNestedType("NetBody", BindingFlags.NonPublic), typeof(PlayerBody.Pose), typeof(bool), typeof(float));
		}

		private static void Indexer(Mod mod)
		{
			_fichier = mod.GetFileBytes("Modeles/betes.bin");
			using (var r = new BinaryReader(new MemoryStream(_fichier)))
			{
				int n = r.ReadInt32(), debut = 4 + n * 13;
				for (int i = 0; i < n; i++)
				{
					char s = (char)r.ReadByte();
					int id = r.ReadInt32(), pos = r.ReadInt32();
					r.ReadInt32();
					_ou[(s, id)] = debut + pos;
				}
			}
		}

		public override void Unload()
		{
			_ou.Clear(); _lus.Clear(); _pretes.Clear(); Table.Clear(); _fichier = null;
		}

		private static Modele Trouver(char sorte, int id)
		{
			if (!_ou.TryGetValue((sorte, id), out int pos))
				return null;
			if (_lus.TryGetValue(pos, out Modele m))
				return m;
			return _lus[pos] = Lire(pos);
		}

		private static Modele Lire(int pos)
		{
			using var r = new BinaryReader(new MemoryStream(_fichier) { Position = pos });
			string S() => Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte()));
			var m = new Modele { Nom = S(), Echelle = r.ReadSingle(), Allure = S(), L = r.ReadUInt16(), H = r.ReadUInt16() };
			var pal = new uint[r.ReadUInt16()];
			for (int i = 0; i < pal.Length; i++) pal[i] = r.ReadUInt32();
			m.Pixels = new byte[m.L * m.H * 4];
			for (int i = 0; i < m.L * m.H; i++) BitConverter.TryWriteBytes(m.Pixels.AsSpan(i * 4), pal[pal.Length <= 256 ? r.ReadByte() : r.ReadUInt16()]);
			int g = r.ReadByte();
			m.Noms = new string[g];
			(m.Sorte, m.Parent, m.Cote, m.Rang, m.Pivot) = (new Piece[g], new sbyte[g], new float[g], new int[g], new Vector3[g]);
			for (int i = 0; i < g; i++)
			{
				string n = m.Noms[i] = S();
				m.Pivot[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
				m.Parent[i] = r.ReadSByte();
				bool cote = n.Length > 2 && n != "dard" && !n.StartsWith("nerf") && (n[^1] == 'g' || n[^1] == 'd');
				m.Cote[i] = cote && n[^1] == 'd' ? -1f : 1f;
				if (n.StartsWith("nerf")) { m.Rang[i] = n[^1] - '0'; n = "nerf"; }
				if (cote) n = n[..^1];
				m.Sorte[i] = n switch { "tete" => Piece.Tete, "couronne" => Piece.Couronne, "lame" => Piece.Lame, "vrille" => Piece.Vrille, "helice" => Piece.Helice, "bras" => Piece.Bras, "coude" => Piece.Coude, "jambe" => Piece.Jambe, "genou" => Piece.Genou, "av" => Piece.Avant, "ar" => Piece.Arriere, "jarret" => Piece.Jarret, "aile" => Piece.Aile, "queue" => Piece.Queue, "queue2" => Piece.Queue2, "cape" => Piece.Cape, "croc" => Piece.Croc, "dard" => Piece.Dard, "elytre" => Piece.Elytre, "robe" => Piece.Robe, "langue" => Piece.Langue, "machoire" => Piece.Machoire, "machoireh" => Piece.MachoireHaut, "machoireb" => Piece.MachoireBas, "nerf" => Piece.Nerf, "roueav" or "rouear" => Piece.Roue, "rubans" => Piece.Ruban, "jambes" => Piece.Pendue, "corps" when m.Nom is "roi" or "reine" => Piece.Avale, _ => Piece.Autre };
			}
			m.Qui = m.Nom switch { "roi" => 1, "cthulhu" or "jumeau" => 2, "cthulhu2" or "jumeau2" => 3, "ver" => 4, "cerveau" => 5, "abeille" => 6, "crane" => 7, "main" => 8, "plantera" => 9, "plantera2" => 10, "golem" => 11, "golemt" => 12, "duc" => 13, "cerf" => 14, "cultiste" => 15, "imper" => 16, "reine" => 17, "soucoupe" => 18, _ => 0 };
			m.Poste = m.Allure.StartsWith("poste"); m.PosteFlotte = m.Allure == "postef";
			m.Quatre = m.Sorte.Contains(Piece.Avant);
			m.Insecte = m.Allure == "insecte";
			m.APattes = m.Quatre || m.Sorte.Contains(Piece.Jambe);
			int f = m.N = r.ReadInt32();
			(m.G, m.P, m.Norm, m.T) = (new sbyte[f], new Vector3[f * 4], new Vector3[f], new Vector2[f * 4]);
			for (int i = 0; i < f; i++) m.G[i] = r.ReadSByte();
			for (int i = 0; i < f * 4; i++) m.P[i] = new Vector3(r.ReadInt16(), r.ReadInt16(), r.ReadInt16()) / 32f;
			for (int i = 0; i < f * 4; i++) m.T[i] = new Vector2(r.ReadUInt16(), r.ReadUInt16()) / 65535f;
			for (int i = 0; i < f; i++)
			{
				Vector3 n = Vector3.Cross(m.P[i * 4 + 2] - m.P[i * 4], m.P[i * 4 + 1] - m.P[i * 4]);
				m.Norm[i] = n.LengthSquared() > 1e-9f ? Vector3.Normalize(n) : Vector3.Up;
			}
			m.Haut = m.P.Max(v => v.Y);
			m.Rayon = m.P.Max(v => v.Length());
			return m;
		}

		// ---- L'état d'une bête : ce qu'elle fait en ce moment, adouci dans le temps.
		private class Suivi
		{
			public int Type;
			public Vector3 Ou;
			public double Vu, Touche = -9, Coup = -9, Saut = -9;
			public float Bal, BalV, Lat, LatV, Saut2, Saut2V, Avance, Monte, Charge, Marche, Vitesse, Verticale, Pas, Air, Course, Hasard, Cap, Virage, Tete, Nuque, Rougi;
			public bool Neuf = true;
			public int Tirs = -1;
			public uint Image;
			public Modele M;
			public object Corps;
			public DynamicVertexBuffer Faces;
			public VertexPositionColorTexture[] Liste;
			public Matrix[] Places;
			public Matrix Tout;
		}

		private static readonly List<Suivi> _suivis = new();
		private static readonly System.Diagnostics.Stopwatch _montre = System.Diagnostics.Stopwatch.StartNew();
		private static double _temps, _menage;
		private static float _dt;
		private static int _numero;

		private static Suivi Suivre(int type, Vector3 ou, float portee = 1.8f)
		{
			Suivi s = null;
			float mieux = portee * portee;
			foreach (Suivi q in _suivis)
				if (q.Type == type && Vector3.DistanceSquared(q.Ou, ou) is float d && d < mieux) { mieux = d; s = q; }
			if (s == null)
				_suivis.Add(s = new Suivi { Type = type, Ou = ou, Vu = _temps, Hasard = _numero++ * 0.618f % 1f });
			return s;
		}

		private static float Vers(float a, float b, float vitesse) => a + (b - a) * (1f - MathF.Exp(-vitesse * _dt));

		private static float Angle(float a) => MathF.IEEERemainder(a, MathF.Tau);

		// Met à jour l'état d'une bête : vitesse, virage, air, pas. devant : direction du regard, à plat.
		private static void Vivre(Suivi s, Vector3 ou, Vector3 devant, float taille)
		{
			float dt = (float)(_temps - s.Vu);
			if (dt < 0.0005f)
				return;
			dt = Math.Min(dt, 0.1f);
			_dt = dt;
			Vector3 e = ou - s.Ou;
			float vy = e.Y / dt;
			e.Y = 0f;
			float d = e.Length(), v = s.Neuf || d > 3f ? 0f : d / dt;
			s.Vitesse = Vers(s.Vitesse, v, 12f);
			s.Verticale = Vers(s.Verticale, s.Neuf ? 0f : MathHelper.Clamp(vy, -30f, 30f), 14f);
			s.Marche = Vers(s.Marche, MathHelper.Clamp(s.Vitesse / 1.6f, 0f, 1f), 9f);
			s.Course = Vers(s.Course, MathHelper.Clamp((s.Vitesse - 4.5f) / 4f, 0f, 1f), 6f);
			s.Air = Vers(s.Air, Math.Abs(s.Verticale) > 1.8f ? 1f : 0f, 12f);
			// La longueur du pas suit la taille : les pieds ne glissent pas.
			s.Pas = (s.Pas + Math.Min(d, 1f) / Math.Max(0.6f, taille * (1.15f + s.Course * 0.5f))) % 1f;
			float cap = MathF.Atan2(devant.Z, devant.X);
			// Ce qui pend a du poids : il reste en arrière quand le corps accélère, dépasse quand il freine, puis se calme.
			float avance = s.Neuf || d > 3f ? 0f : (e.X * devant.X + e.Z * devant.Z) / dt, monte = s.Neuf ? 0f : MathHelper.Clamp(vy, -40f, 40f);
			float pousse = s.Neuf ? 0f : MathHelper.Clamp(avance - s.Avance, -6f, 6f), leve = s.Neuf ? 0f : MathHelper.Clamp(monte - s.Monte, -8f, 8f);
			(s.Avance, s.Monte) = (Vers(s.Avance, avance, 16f), Vers(s.Monte, monte, 16f));
			float lourd = MathHelper.Clamp(1.5f / MathF.Sqrt(MathF.Max(0.4f, taille)), 0.55f, 1.5f); // un géant balance lentement
			Ressort(ref s.Bal, ref s.BalV, pousse * 34f, 62f * lourd * lourd, 5.2f * lourd, dt, 26f);
			Ressort(ref s.Lat, ref s.LatV, s.Virage * 10f, 54f * lourd * lourd, 5f * lourd, dt, 22f);
			Ressort(ref s.Saut2, ref s.Saut2V, leve * 1.1f, 90f * lourd * lourd, 6f * lourd, dt, 1f);
			s.Charge = Vers(s.Charge, MathHelper.Clamp((MathF.Sqrt(avance * avance + monte * monte) - 11f) / 9f, 0f, 1f) * (avance > -2f ? 1f : 0f), s.Neuf ? 60f : 7f);
			s.Virage = Vers(s.Virage, s.Neuf ? 0f : MathHelper.Clamp(Angle(cap - s.Cap) / dt, -6f, 6f), 8f);
			s.Cap = cap;
			s.Ou = ou;
			s.Vu = _temps;
			s.Neuf = false;
		}

		private static void Ressort(ref float x, ref float v, float pousse, float raideur, float frein, float dt, float max)
		{
			for (int i = dt > 0.02f ? 1 + (int)(dt / 0.02f) : 1, n = i; i > 0; i--)
			{
				v += (pousse * 6f - raideur * x - frein * v) * (dt / n);
				x = MathHelper.Clamp(x + v * (dt / n), -max, max);
				if (MathF.Abs(x) >= max) v = 0f;
			}
		}

		private static float Adoucir(float x) => x * x * (3f - 2f * x);
		private static float Pic(float x, float debut, float haut, float fin) => x < debut || x > fin ? 0f : x < haut ? Adoucir((x - debut) / (haut - debut)) : Adoucir((fin - x) / (fin - haut));

		// ---- Les gestes. Angles en degrés : X roule sur le côté, Y tourne, Z penche vers l'avant ou l'arrière (positif : vers le haut et l'avant pour un membre qui pend).
		private struct Allure
		{
			public float T, Marche, Course, Air, Vol, Pas, Montee, Virage, Coup, Touche, Tete, Nuque, H, Bal, Lat, Gel, Charge;
			public Modele M;
		}

		private static Vector3 Geste(Piece p, float c, int rang, in Allure a)
		{
			float t = a.Pas * MathF.Tau, s = MathF.Sin(t), co = MathF.Cos(t), souffle = MathF.Sin(a.T * 1.9f + a.H * 6f);
			float m = a.Marche * (1f - a.Air * 0.7f), r = 1f - m, ampl = 26f + 16f * a.Course;
			// Coup : armer (vers l'arrière), frapper vite, revenir doucement.
			float arme = Pic(a.Coup, 0f, 0.28f, 0.42f), frappe = Pic(a.Coup, 0.3f, 0.46f, 1f);
			// Les boss rugissent de temps en temps : la tête se lève, la gueule s'ouvre en grand et tremble.
			float cycle = (a.T * 0.13f + a.H) % 1f, rugit = a.M.Lourd && a.Coup < 0f ? Pic(cycle, 0.80f, 0.86f, 0.99f) : 0f, tremble = rugit * MathF.Sin(a.T * 46f), force = a.M.Lourd ? 1.7f : 1f;
			float bal = a.Bal, lat = a.Lat, ch = a.Charge;
			switch (p)
			{
				case Piece.Avale: return new(7f * MathF.Sin(a.T * 0.7f) - lat * 0.8f, 16f * MathF.Sin(a.T * 0.31f + a.H * 9f), 9f * MathF.Sin(a.T * 0.9f) - bal * 0.8f - a.Gel * 9f); // le ninja flotte, avec un temps de retard sur la gelée
				case Piece.Ruban: return new(4f * MathF.Sin(a.T * 1.3f) + lat * 0.9f, 5f * MathF.Sin(a.T * 0.9f + 1f), 5f * MathF.Sin(a.T * 1.7f + a.H * 7f) - m * 12f - bal * 1.2f + a.Montee * 0.8f);
				case Piece.Pendue: return new(2f * MathF.Sin(a.T * 1.1f) + lat * 0.5f, 0, 4f * MathF.Sin(a.T * 1.5f + a.H * 5f) - m * 18f - ch * 16f - bal * 0.9f);
				case Piece.Jambe:
					return a.M.Vole ? new(0, 0, -16f + 7f * MathF.Sin(a.T * 3f + c) - 6f * a.Marche) : new(0, 0, m * ampl * s * c + a.Air * (c * 16f + 8f) - frappe * 6f * c);
				case Piece.Genou:
					if (a.M.Quatre) return new(0, 0, -m * (30f + 18f * a.Course) * MathF.Max(0f, MathF.Cos(t + (c > 0f ? 0f : MathF.PI))) - a.Air * 25f);
					return new(0, 0, a.M.Vole ? -22f + 5f * souffle : -m * (34f + 26f * a.Course) * MathF.Max(0f, co * c) - m * 5f - a.Air * 30f);
				case Piece.Bras:
				{
					// Bras tendus des morts-vivants : ils tanguent ; les autres balancent en sens opposé des jambes.
					float balance = -m * (15f + 14f * a.Course) * s * c, leve = souffle * 2.5f * r + c * 1.5f * MathF.Sin(a.T * 0.8f + a.H * 9f);
					float coup = c < 0f ? arme * 52f - frappe * 38f : arme * 22f - frappe * 20f;
					return new(c * (-3f * r - a.Air * 24f - a.Touche * 18f), c * 5f * MathF.Sin(a.T * 1.1f + a.H * 5f) * r - c * frappe * 14f, balance + leve + coup + a.Air * 18f + a.Touche * 24f - bal * (a.M.Lourd ? 0.7f : 0.45f));
				}
				case Piece.Coude:
					return new(0, 0, 4f + 3f * MathF.Sin(a.T * 1.3f + c + a.H * 4f) + m * 9f * (0.5f - 0.5f * s * c) + arme * 34f - frappe * 8f + a.Course * 12f);
				case Piece.Avant:
				case Piece.Arriere:
				{
					if (a.M.Insecte)
					{
						// Deux trépieds : pendant qu'un groupe pousse au sol, l'autre se lève et avance.
						float ph = t * 1.6f + (p == Piece.Avant == c > 0f ? 0f : MathF.PI);
						return new(-c * m * 11f * MathF.Max(0f, MathF.Cos(ph)) - c * souffle * 0.8f * r, c * m * 17f * MathF.Sin(ph), arme * 10f);
					}
					if (a.M.Allure == "saute")
					{
						float b = p == Piece.Avant ? 1f : -1f;
						return new(0, 0, m * 38f * b * s + a.Air * 34f * b);
					}
					// Au pas et au trot les diagonales avancent ensemble ; au galop, l'avant puis l'arrière.
					float trot = (p == Piece.Avant ? 1f : -1f) * c, dec = p == Piece.Avant ? (c > 0f ? 0f : 0.5f) : (c > 0f ? 2.9f : 3.4f);
					float jambe = MathHelper.Lerp(trot * s, MathF.Sin(t + dec), a.Course);
					float air = p == Piece.Avant ? 42f : -40f;
					return new(0, 0, m * (24f + 16f * a.Course) * jambe * (1f - a.Air) + a.Air * air * 0.8f + (p == Piece.Avant ? arme * 24f - frappe * 10f : 0f));
				}
				case Piece.Jarret:
					return new(0, 0, m * (22f + 16f * a.Course) * MathF.Max(0f, MathF.Cos(t + (c > 0f ? MathF.PI : 0f))) + a.Air * 22f);
				case Piece.Aile:
				{
					if (a.Vol > 0.5f)
					{
						// Le battement descend plus vite qu'il ne remonte.
						float w = a.T * (a.M.Haut * a.M.Echelle < 34f ? 26f : a.M.Haut * a.M.Echelle < 70f ? 11f : 6.2f) + a.H * 6f;
						if (a.M.Nom == "imper")
						{
							float v = a.T * 5.2f + a.H * 6f;
							return new(c * 3f * MathF.Sin(v * 0.5f), c * (6f + (17f + 9f * a.Marche) * MathF.Sin(v)), 4f * MathF.Cos(v));
						}
						if (a.M.Qui == 6) { float z = a.T * 44f; return new(c * (10f + 19f * MathF.Sin(z)), c * (6f * MathF.Cos(z) - ch * 24f), 7f * MathF.Cos(z)); } // l'abeille bourdonne
						float bat = MathF.Sin(w + 0.45f * MathF.Sin(w)) * (1f - 0.75f * ch);
						return new(c * (13f + (27f + 8f * a.Marche) * bat), c * (-8f * MathF.Cos(w) - 10f * a.Marche - ch * 34f), 6f * MathF.Cos(w) - bal * 0.3f);
					}
					float ouvre = MathF.Max(a.Air, MathF.Max(a.Touche, frappe * 0.6f)), plie = 1f - ouvre;
					return new(c * (34f * plie + ouvre * 34f * MathF.Sin(a.T * 22f)), -c * 66f * plie, 0);
				}
				case Piece.Vrille: return new(0, a.T * (c > 0f ? 50f : -34f) * (1f + 2f * frappe) % 360f, 0);
				case Piece.Helice: return new(a.T * (c > 0f ? 70f : -48f) % 360f, 0, 0);
				case Piece.Tete:
				{
					if (a.M.Poste) return new(0, a.Tete, a.Nuque + 7f * Pic(a.Coup, 0f, 0.1f, 0.6f)); // elle vise, et le tir la relève
					float curieux = MathF.Sin(a.T * 0.43f + a.H * 20f) * MathF.Sin(a.T * 0.19f + a.H * 11f);
					return new(3f * MathF.Sin(a.T * 0.7f + a.H * 8f) * r + a.Touche * 10f, a.Tete + 20f * curieux * r * (Math.Abs(a.Tete) < 1f ? 1f : 0.15f), a.Nuque + 1.8f * souffle * r + rugit * 15f + tremble * 1.6f + (arme * 10f - frappe * 15f) * (a.M.Lourd ? 1f : 0f) + m * 3f * MathF.Sin(2f * t) + arme * 14f - frappe * 24f + a.Touche * 16f - bal * 0.35f - ch * 8f);
				}
				case Piece.Couronne:
				{
					// Elle ballotte avec un temps de retard sur la gelée et se soulève quand il retombe.
					float w = a.T * 4.6f + a.H * 8f - 0.9f;
					return new(4f * MathF.Sin(w * 0.5f) + lat * 0.9f, 0, 3.5f * MathF.Sin(w) - bal * 0.9f - a.Gel * 14f - MathHelper.Clamp(a.Montee, -12f, 12f) * 0.9f + frappe * 9f);
				}
				case Piece.Lame: return new(0, 0, -(a.T * (900f + 500f * frappe)) % 360f);
				case Piece.Machoire: return new(0, 0, -2.5f - 2f * souffle - arme * 30f + frappe * 4f - a.Touche * 16f);
				case Piece.MachoireHaut: return new(tremble * 1.2f, 0, ch * 20f + Mache(in a) * 9f + 3f + 4f * souffle + rugit * 17f + arme * 26f * force - frappe * 14f + a.Touche * 10f + m * 6f * MathF.Abs(s));
				case Piece.MachoireBas: return new(tremble * 1.2f, 0, -ch * 24f - Mache(in a) * 12f - 3f - 4f * souffle - rugit * 24f - arme * 22f * force + frappe * 9f - a.Touche * 10f - m * 4f * MathF.Abs(s));
				case Piece.Langue: return new(4f * MathF.Sin(a.T * 2.3f) + tremble * 5f, 9f * MathF.Sin(a.T * 1.7f + a.H * 3f), 6f * MathF.Sin(a.T * 3.1f) + m * 8f * s);
				case Piece.Queue: return new(0, -lat * 1.3f + (10f + 10f * m + (a.M.Qui == 13 ? 8f : 0f)) * MathF.Sin(a.M.Flotte ? a.T * 5f : m > 0.3f ? t : a.T * 2.1f + a.H * 5f), 3f * souffle - 8f * a.Course - a.Montee * 1.2f + arme * 12f - bal * 0.5f);
				case Piece.Queue2: return new(0, -lat * 1.9f + (13f + 11f * m + (a.M.Qui == 13 ? 12f : 0f)) * MathF.Sin((a.M.Flotte ? a.T * 5f : m > 0.3f ? t : a.T * 2.1f + a.H * 5f) - 1.1f), 5f * MathF.Sin(a.T * 1.9f + a.H * 6f - 0.8f) - bal * 0.9f);
				case Piece.Cape: return new(2f * MathF.Sin(a.T * 1.3f) + lat * 0.8f, 0, -bal * 1.1f + -3f + 2.5f * souffle - m * (20f + 26f * a.Course) + m * 5f * MathF.Sin(2f * t) + MathHelper.Clamp(a.Montee, -10f, 4f) * 5f);
				case Piece.Robe: return new(m * 4f * s + 1.2f * souffle + lat * 0.45f, 0, -bal * 0.6f - ch * 10f - m * 5f + m * 3f * MathF.Sin(2f * t));
				case Piece.Croc: return new(0, -c * (6f + 9f * MathF.Sin(a.T * 3.4f + a.H * 4f) + arme * 30f - frappe * 26f + ch * 16f), 2f * souffle - bal * 0.3f);
				case Piece.Dard: return new(lat * 0.6f, 4f * MathF.Sin(a.T * 1.6f + a.H * 5f), (a.M.Qui == 6 ? 4f * MathF.Sin(a.T * 7f) * (1f - m) + ch * 34f : 0f) - bal * 0.9f + 5f * MathF.Sin(a.T * 2.6f + a.H * 5f) + frappe * 38f - arme * 10f);
				case Piece.Elytre: return new(-c * (a.Air * 48f + a.Touche * 30f), c * a.Air * 16f, 0);
				case Piece.Nerf:
				{
					// Une onde qui court de tentacule en tentacule, traînée vers l'arrière par la vitesse.
					float w = a.T * 2.7f + rang * 0.95f + a.H * 9f;
					float vif = a.M.Lourd ? 1.35f + rugit : 1f;
					if (a.M.Nom == "imper") return new((rang == 0 ? 1f : -1f) * (4f + 3f * MathF.Sin(a.T * 1.7f + a.H * 9f)) + a.Virage * 2f, 0, 3f * MathF.Sin(a.T * 1.3f + rang) - m * 14f + a.Montee * 0.9f); // la robe ondule, elle ne se tord pas
					float calme = 1f - 0.55f * ch, fouet = ch * 5f * MathF.Sin(a.T * 21f + rang * 1.7f);
					return new(11f * vif * calme * MathF.Sin(w) + lat * 0.9f + fouet, 9f * vif * calme * MathF.Sin(w * 0.8f + 1f) - lat * 0.7f, 11f * vif * calme * MathF.Cos(w) - bal * 1.1f + fouet - m * 20f * calme + a.Montee * 1.5f + frappe * 24f * MathF.Sin(rang * 2f));
				}
				case Piece.Roue: return new(0, 0, -a.Pas * 360f);
			}
			return Vector3.Zero;
		}

		// Les gueules vivantes mâchonnent, le crâne claque des dents par crises.
		private static float Mache(in Allure a)
		{
			if (a.M.Qui is 3 or 10) { float q = a.T * (a.M.Qui == 3 ? 5.2f : 3.4f) + a.H * 6f; return MathF.Max(0f, MathF.Sin(q + 0.6f * MathF.Sin(q))) * (1f - a.Charge); }
			if (a.M.Qui == 7) { float q = (a.T * 0.21f + a.H) % 1f; return q > 0.62f && q < 0.86f ? 0.55f * MathF.Max(0f, MathF.Sin(a.T * 27f)) : 0f; }
			return 0f;
		}

		private static Matrix Tourne(Vector3 d) => Matrix.CreateRotationZ(MathHelper.ToRadians(d.Z)) * Matrix.CreateRotationX(MathHelper.ToRadians(d.X)) * Matrix.CreateRotationY(MathHelper.ToRadians(d.Y));

		// Le corps entier : souffle, rebond du pas, inclinaison dans la course et les virages, recul sous un coup, élan d'attaque.
		private static Matrix Ensemble(in Allure a, bool cavalier)
		{
			Modele m = a.M;
			if (m.Poste) return Matrix.CreateTranslation(0f, m.PosteFlotte ? 1.1f * MathF.Sin(a.T * 1.7f + a.H * 7f) : 0f, 0f);
			float t = a.Pas * MathF.Tau, souffle = MathF.Sin(a.T * 1.9f + a.H * 6f), arme = Pic(a.Coup, 0f, 0.28f, 0.42f), frappe = Pic(a.Coup, 0.3f, 0.46f, 1f);
			float haut = 0f, avance = 0f, roule = 0f, tourne = 0f, penche = 0f, etire = 1f + 0.012f * souffle * (1f - a.Marche);
			if (m.APattes && !m.Vole)
			{
				float k = m.Haut * 0.03f;
				haut = a.Marche * k * (m.Insecte ? 0.4f : 1f) * (MathF.Abs(MathF.Cos(t)) - 0.35f) * (1f + a.Course);
				roule = m.Quatre ? 0f : a.Marche * 2.6f * MathF.Sin(t);
				tourne = m.Quatre ? 0f : a.Marche * 4f * MathF.Sin(t);
				penche = -a.Marche * (m.Quatre ? 0f : 3f + 8f * a.Course) + (m.Quatre ? a.Course * 4f * MathF.Sin(t) : 0f);
			}
			else if (m.Vole || m.Flotte)
			{
				haut = m.Haut * 0.035f * MathF.Sin(a.T * 2.3f + a.H * 7f);
				roule = 3f * MathF.Sin(a.T * 1.5f + a.H * 4f);
				penche = -a.Marche * 9f + 2.5f * MathF.Sin(a.T * 1.9f + a.H * 3f);
			}
			else
				etire = 1f + 0.03f * souffle;
			float gonfle = 1f, file = 1f;
			switch (m.Qui)
			{
				case 5: gonfle += 0.055f * (MathF.Pow(MathF.Max(0f, MathF.Sin(a.T * 3.7f)), 6f) + 0.6f * MathF.Pow(MathF.Max(0f, MathF.Sin(a.T * 3.7f - 0.95f)), 6f)); break; // deux battements, comme un cœur
				case 9: case 10: gonfle += 0.03f * MathF.Sin(a.T * 2.1f); roule += 5f * MathF.Sin(a.T * 0.8f + a.H * 3f); break;
				case 2: case 3: roule += 4f * MathF.Sin(a.T * 0.9f) * (1f - a.Charge); penche += 4f * MathF.Sin(a.T * 1.3f + 1f) * (1f - a.Marche); break;
				case 7: haut += m.Haut * 0.02f * MathF.Sin(a.T * 1.7f); roule += 5f * MathF.Sin(a.T * 1.1f + a.H * 5f); break;
				case 11: case 14: { float pose = MathF.Pow(MathF.Abs(MathF.Sin(t)), 8f) * a.Marche; haut -= pose * m.Haut * 0.012f; etire -= pose * 0.035f; break; } // chaque pas écrase le sol
				case 13: penche += 5f * MathF.Sin(a.T * 2.5f) * a.Marche; tourne += 5f * MathF.Sin(a.T * 2.5f + 0.9f) * (0.4f + a.Marche); break; // il nage
				case 6: haut += m.Haut * 0.012f * MathF.Sin(a.T * 9f); break;
				case 15: case 16: haut += m.Haut * 0.02f * MathF.Sin(a.T * 1.4f); break;
			}
			if (m.Lourd)
			{
				// Une charge l'allonge dans la direction de l'élan, le freinage le tasse.
				file = 1f + 0.13f * a.Charge; etire *= 1f - 0.05f * a.Charge;
				penche -= a.Charge * (m.Qui is 2 or 3 or 4 or 9 or 10 ? 0f : 9f);
				float cri = (a.T * 0.13f + a.H) % 1f, secoue = a.Coup < 0f ? Pic(cri, 0.80f, 0.86f, 0.99f) : 0f;
				avance += secoue * 0.006f * m.Haut * MathF.Sin(a.T * 52f); gonfle += secoue * 0.03f;
			}
			if (m.Nom is "slime" or "roi" or "reine")
			{
				// Une gelée : elle s'étire en l'air, s'écrase au sol et tremblote au repos.
				etire = 1f + MathHelper.Clamp(a.Montee * 0.03f, -0.1f, 0.26f) + 0.045f * MathF.Sin(a.T * 4.6f + a.H * 8f) - arme * 0.2f + frappe * 0.16f + a.Gel * 0.28f;
				etire = MathHelper.Clamp(etire, 0.74f, 1.30f);
				haut = roule = penche = 0f;
			}
			roule += MathHelper.Clamp(a.Virage, -4f, 4f) * (m.Vole || m.Flotte ? 6f : 1.6f);
			penche += a.Bal * (m.Vole || m.Flotte ? 0.45f : 0.2f); roule += a.Lat * 0.15f;
			penche += a.Touche * 13f + arme * 7f - frappe * (m.Quatre ? 7f : 13f);
			avance += (frappe * 0.1f - arme * 0.05f - a.Touche * 0.07f) * m.Haut;
			if (cavalier) (haut, avance, roule, penche, tourne, etire) = (haut * 0.35f, 0f, roule * 0.35f, penche * 0.2f, 0f, 1f); if (cavalier) (gonfle, file) = (1f, 1f);
			float large = 1f / MathF.Sqrt(etire);
			bool centre = m.Vole || m.Flotte && m.Nom != "slime";
			var c = new Vector3(0f, centre ? -m.Haut * 0.5f : 0f, 0f);
			return Matrix.CreateTranslation(c) * Matrix.CreateScale(large * gonfle * file, etire * gonfle, large * gonfle) * Tourne(new Vector3(roule, tourne, penche)) * Matrix.CreateTranslation(-c + new Vector3(avance, haut, 0f));
		}

		private static readonly Matrix[] _pieces = new Matrix[64];

		// La place de chaque pièce ; renvoie celle du corps.
		private static Matrix Placer(in Allure a, in Matrix vers, bool cavalier, Matrix[] pieces)
		{
			Modele m = a.M;
			Matrix tout = Ensemble(in a, cavalier) * vers;
			for (int i = 0; i < m.Sorte.Length; i++)
			{
				Matrix q = Matrix.CreateTranslation(-m.Pivot[i] - (m.Poste && m.Sorte[i] == Piece.Tete ? new Vector3(2.2f * Pic(a.Coup, 0f, 0.08f, 0.5f), 0f, 0f) : Vector3.Zero)) * Tourne(Geste(m.Sorte[i], m.Cote[i], m.Rang[i], in a)) * Matrix.CreateTranslation(m.Pivot[i]);
				pieces[i] = m.Parent[i] >= 0 ? q * pieces[m.Parent[i]] : q * tout;
			}
			return tout;
		}

		// Les gros modèles sont envoyés une seule fois à la carte graphique : ensuite, seules les places des pièces changent.
		private static void Ranger(Modele m)
		{
			GraphicsDevice g = Main.instance.GraphicsDevice;
			if (m.Fixe != null && !m.Sommets.IsDisposed && !((Texture2D)Champ("Texture").GetValue(m.Fixe)).IsDisposed) return;
			// Les pièces pleines d'abord, la gelée transparente en dernier.
			int Ordre(int k) => k >= 0 && m.Noms[k] == "gel" ? 1 : 0;
			var ordre = Enumerable.Range(-1, m.Sorte.Length + 1).Where(k => Array.IndexOf(m.G, (sbyte)k) >= 0).OrderBy(Ordre).ToArray();
			var l = new VertexPositionColorTexture[m.N * 4];
			var debut = new int[ordre.Length]; var nb = new int[ordre.Length];
			int n = 0;
			for (int o = 0; o < ordre.Length; o++)
			{
				debut[o] = n;
				for (int f = 0; f < m.N; f++)
				{
					if (m.G[f] != ordre[o]) continue;
					Vector3 no = m.Norm[f];
					float c = (no.Y > 0f ? 0.86f + 0.14f * no.Y : 0.86f + 0.24f * no.Y) - 0.07f * MathF.Abs(no.X);
					byte b = (byte)MathHelper.Clamp(c * 255f, 0f, 255f);
					for (int v = 0; v < 4; v++) l[n++] = new VertexPositionColorTexture(m.P[f * 4 + v], new Color(b, b, b, (byte)255), m.T[f * 4 + v]);
				}
				nb[o] = (n - debut[o]) / 4;
			}
			m.Sommets?.Dispose();
			m.Sommets = new DynamicVertexBuffer(g, VertexPositionColorTexture.VertexDeclaration, l.Length, BufferUsage.WriteOnly);
			m.Sommets.SetData(l);
			object corps = Activator.CreateInstance(_corps, true);
			Champ("Vertices").SetValue(corps, m.Sommets);
			Champ("Texture").SetValue(corps, m.Image());
			Champ("First").SetValue(corps, debut);
			Champ("Quads").SetValue(corps, nb);
			Champ("Height").SetValue(corps, Enumerable.Repeat(m.Haut, nb.Length).ToArray());
			Champ("HalfWidth").SetValue(corps, m.Rayon);
			Champ("Reach").SetValue(corps, m.Rayon * 1.5f);
			Champ("Plan").SetValue(corps, (byte)5);
			Champ("FrameWidth").SetValue(corps, m.L);
			Champ("FrameHeight").SetValue(corps, m.H);
			(m.Fixe, m.Tranches) = (corps, ordre);
		}

		private static int Poser(in Allure a, in Matrix vers, bool cavalier, float plafond, ref VertexPositionColorTexture[] l)
		{
			Modele m = a.M;
			Matrix tout = Placer(in a, in vers, cavalier, _pieces);
			if (l == null || l.Length < m.N * 4) l = new VertexPositionColorTexture[m.N * 4];
			int n = 0;
			float inv = 1f / new Vector3(vers.M21, vers.M22, vers.M23).Length();
			for (int f = 0; f < m.N; f++)
			{
				ref readonly Matrix t = ref (m.G[f] >= 0 ? ref _pieces[m.G[f]] : ref tout);
				Vector3 no = m.Norm[f];
				float ny = (no.X * t.M12 + no.Y * t.M22 + no.Z * t.M32) * inv, nx = (no.X * t.M11 + no.Y * t.M21 + no.Z * t.M31) * inv;
				float o = ny > 0f ? 0.86f + 0.14f * ny : 0.86f + 0.24f * ny;
				o -= 0.07f * MathF.Abs(nx);
				byte b = (byte)MathHelper.Clamp(o * 255f, 0f, 255f);
				var k = new Color(b, b, b, (byte)255);
				float bas = float.MaxValue;
				for (int v = 0; v < 4; v++)
				{
					Vector3 p = m.P[f * 4 + v];
					ref VertexPositionColorTexture s = ref l[n + v];
					s.Position = new Vector3(p.X * t.M11 + p.Y * t.M21 + p.Z * t.M31 + t.M41, p.X * t.M12 + p.Y * t.M22 + p.Z * t.M32 + t.M42, p.X * t.M13 + p.Y * t.M23 + p.Z * t.M33 + t.M43);
					s.Color = k;
					s.TextureCoordinate = m.T[f * 4 + v];
					bas = Math.Min(bas, s.Position.Y);
				}
				if (bas <= plafond) n += 4;
			}
			Poses++;
			return n;
		}

		private static Allure DeSuivi(Suivi s, Modele m, bool vol) => new()
		{
			M = m, T = (float)(_temps % 3600.0), H = s.Hasard, Marche = s.Marche, Course = s.Course, Pas = s.Pas, Virage = s.Virage, Montee = s.Verticale, Bal = s.Bal, Lat = s.Lat, Gel = s.Saut2, Charge = m.Lourd ? s.Charge : s.Charge * 0.6f, Tete = s.Tete, Nuque = s.Nuque, Vol = vol ? 1f : 0f,
			Air = m.Vole || m.Flotte ? 0f : s.Air, Coup = (float)((_temps - s.Coup) / 0.75) is float c && c < 1f ? c : -1f, Touche = MathF.Max(0f, 1f - (float)(_temps - s.Touche) / 0.35f)
		};

		// ---- Les branchements.
		private static readonly Dictionary<string, FieldInfo> _champs = new();
		private static FieldInfo Champ(string n) => _champs.TryGetValue(n, out FieldInfo f) ? f : _champs[n] = _corps.GetField(n, Jeu.Tout);

		// Un modèle de notre fichier, prêt à dessiner : pour ce qui a ses propres gestes.
		internal class Sculpture { public object Corps; public float Echelle; public int[] Tranches, Parents; public string[] Noms; public Vector3[] Pivots; }
		private static readonly Dictionary<int, Sculpture> _pretes = new();
		internal static Sculpture Piece3D(int id)
		{
			if (Main.dedServ && _fichier == null) Indexer(Foueville.Moi);
			if (Trouver('X', id) is not { } m) return null;
			if (Main.dedServ) return new Sculpture { Corps = id, Echelle = m.Echelle, Tranches = Enumerable.Range(0, m.Noms.Length).ToArray(), Parents = m.Parent.Select(x => (int)x).ToArray(), Noms = m.Noms, Pivots = m.Pivot };
			Ranger(m);
			if (_pretes.TryGetValue(id, out Sculpture s) && s.Corps == m.Fixe) return s;
			return _pretes[id] = new Sculpture { Corps = m.Fixe, Echelle = m.Echelle, Tranches = m.Tranches, Parents = m.Parent.Select(x => (int)x).ToArray(), Noms = m.Noms, Pivots = m.Pivot };
		}

		// Nos propres créatures ont un numéro qui change selon les mods installés.
		private static (char, int) Cle(int type) => type == Patron.Id ? ('X', 10) : type == Stagiaire.Id ? ('X', 11) : type == ChefDeService.Id ? ('X', 13) : ('N', type);

		private static object Bloc(OrigBloc orig, object soi, NPC n, in MobKind k, bool autre, bool loin)
		{
			object m = orig(soi, n, in k, autre, loin);
			if (m != null && !autre && !Table.TryGetValue(m, out _) && _ou.ContainsKey(Cle(n.type)))
			{
				var plan = Champ("Block").GetValue(m) as BodyPlan;
				Table.Add(m, new Lien { M = Trouver(Cle(n.type).Item1, Cle(n.type).Item2), Deux = Trouver('N', -n.type), Seuil = n.type == 262 ? 4 : 3, Type = n.type, Milieu = plan != null && (plan.Middle || plan.PointsDown), Mechant = n.damage > 0 && !n.friendly });
			}
			return m;
		}

		private static object Familier(OrigFamilier orig, object soi, int type, bool debout)
		{
			object m = orig(soi, type, debout);
			if (m != null && !Table.TryGetValue(m, out _) && _ou.ContainsKey(('P', type)))
				Table.Add(m, new Lien { M = Trouver('P', type), Type = -type, Milieu = !debout, Familier = true });
			return m;
		}

		// ---- Sentinelles : le socle reste planté, la tête suit la cible, le tir la fait reculer.
		private delegate bool OrigPoste(object soi, Minions tous, Minion b, in MinionKind k, Projectile p, Texture2D t, int image, int haut, float taille, Vector3 ou, bool debout, Vector3 couleur, float opacite);
		private delegate bool HookPoste(OrigPoste orig, object soi, Minions tous, Minion b, in MinionKind k, Projectile p, Texture2D t, int image, int haut, float taille, Vector3 ou, bool debout, Vector3 couleur, float opacite);
		private static MethodInfo _dessiner;
		private delegate MinionKind OrigDecrire(int type, int effet, Func<int, int> tir);

		// Les sentinelles de l'Armée des anciens restaient en l'air là où on les lançait : elles tombent et se posent.
		private static MinionKind Decrire(OrigDecrire orig, int type, int effet, Func<int, int> tir)
		{
			MinionKind k = orig(type, effet, tir);
			if (type is 663 or 665 or 667 or (>= 677 and <= 679) or (>= 688 and <= 693)) k.Floats = false;
			return k;
		}


		private static bool Poste(OrigPoste orig, object soi, Minions tous, Minion b, in MinionKind k, Projectile p, Texture2D t, int image, int haut, float taille, Vector3 ou, bool debout, Vector3 couleur, float opacite)
		{
			if (_dessiner == null || !Reglages.Moi.Sculptures || !_ou.ContainsKey(('P', k.Id)) || k.Family != MinionFamily.Sentry && k.Id != ProjectileID.AbigailMinion)
				return orig(soi, tous, b, in k, p, t, image, haut, taille, ou, debout, couleur, opacite);
			try
			{
				Modele m = Trouver('P', k.Id);
				Suivi s = Suivre(-200000 - b.Serial, ou + _oeil, 6f);
				if (s.Image != _image)
				{
					float dt = Math.Clamp((float)(_temps - s.Vu), 0f, 0.1f);
					_dt = dt;
					Vector3 vers = b.Point.LengthSquared() > 0.01f ? b.Point : b.Heading;
					if (m.Nom == "abigail") { vers = new Vector3(b.Heading.X, 0f, b.Heading.Z); }
					if (m.Nom == "lunaire") vers = new Vector3(-ou.X, 0f, -ou.Z); // le portail fait toujours face à celui qui le regarde
					if (vers.LengthSquared() < 0.01f) vers = -Vector3.UnitZ;
					Viser(s, Vector3.Normalize(vers), m.Nom is "hydre" or "houndius" or "arachne" or "lunaire" or "abigail");
					if (s.Tirs >= 0 && b.Attacks != s.Tirs) s.Coup = _temps;
					s.Tirs = b.Attacks;
					s.Ou = ou + _oeil;
					s.Neuf = false;
					Remplir(s, m, new Lien { M = m, Milieu = !debout, Familier = true });
					s.Image = _image;
				}
				s.Vu = _temps;
				_dessiner.Invoke(soi, new object[] { s.Corps, 0, Matrix.CreateScale(1f / 16f) * Matrix.CreateRotationY(m.Nom is "hydre" or "houndius" or "arachne" or "lunaire" or "abigail" ? s.Cap : 0f) * Matrix.CreateTranslation(ou), couleur, m.Nom == "abigail" ? opacite * 0.88f : opacite });
				return true;
			}
			catch (Exception e)
			{
				_dessiner = null;
				Foueville.Moi.Logger.Warn("Sentinelles abandonnées : " + e);
				return orig(soi, tous, b, in k, p, t, image, haut, taille, ou, debout, couleur, opacite);
			}
		}

		// L'hydre tourne tout entière et ne lève que la tête ; les autres tournent la tête sur leur socle.
		private static void Viser(Suivi s, Vector3 vers, bool entiere)
		{
			float cap = MathF.Atan2(-vers.X, -vers.Z), haut = MathHelper.ToDegrees(MathF.Asin(Math.Clamp(vers.Y, -1f, 1f)));
			s.Cap = s.Neuf ? cap : s.Cap + Angle(cap - s.Cap) * (1f - MathF.Exp(-9f * _dt));
			s.Nuque = Vers(s.Nuque, Math.Clamp(haut, -35f, entiere ? 50f : 75f), 9f);
			s.Tete = entiere ? 0f : MathHelper.ToDegrees(s.Cap);
		}

		private static readonly FieldInfo _accessoires = typeof(EntityRenderer).GetField("_bossParts", Jeu.Tout);

		private static readonly FieldInfo _ombre = typeof(EntityRenderer).GetField("_ghost", Jeu.Tout);
		private static readonly FieldInfo _mur = typeof(EntityRenderer).GetField("_wallMesh", Jeu.Tout);

		// Les morceaux que le jeu dessine à part : couronnes, cristal, ailes de la Reine, organes du Mur de chair.
		private enum Part : byte { Rien, Cache, Aile, Mur }
		private class Marque { public Part Quoi; }
		private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Marque> Marques = new();

		private static Part Quoi(object soi, object corps)
		{
			if (Marques.TryGetValue(corps, out Marque m)) return m.Quoi;
			var p = Part.Rien;
			if (_mur?.GetValue(soi) == corps) p = Part.Mur;
			else if (_accessoires?.GetValue(soi) is System.Collections.IDictionary d)
			{
				if (d.Contains("Extra_39") && d["Extra_39"] == corps) p = Part.Cache; // notre Roi Slime porte déjà sa couronne
				foreach (string n in new[] { "Crown", "Crystal" }) if (d.Contains("Queen Slime " + n) && d["Queen Slime " + n] == corps) p = Part.Cache;
				if (d.Contains("Queen Slime Wings") && d["Queen Slime Wings"] == corps) p = Part.Aile;
			}
			Marques.Add(corps, new Marque { Quoi = p });
			return p;
		}

		private static bool Morceau(OrigCorps orig, object soi, object corps, int image, in Matrix place, Vector3 couleur, float opacite)
		{
			switch (Quoi(soi, corps))
			{
				case Part.Cache: return true;
				case Part.Aile:
				{
					if (Trouver('X', 1) is not { } m) return false;
					// Le jeu fige l'image 1 pendant une charge : les ailes se plaquent en arrière.
					float t = (float)(_temps % 3600.0), w = t * 7.5f + 0.5f * MathF.Sin(t * 7.5f);
					if (_image != _aileImage) { if (image != 1) _aileFige = _image; _aileImage = _image; }
					_plie = Vers(_plie, _image - _aileFige > 10 ? 1f : 0f, 5f);
					float bat = (14f + 25f * MathF.Sin(w)) * (1f - _plie) + 12f * _plie, arriere = 9f * MathF.Cos(w) * (1f - _plie) + 44f * _plie;
					Tracer(orig, soi, m, Face(m.Echelle) * Matrix.CreateRotationZ(MathHelper.ToRadians(bat)) * Matrix.CreateRotationY(MathHelper.ToRadians(arriere)) * place, couleur, opacite);
					return true;
				}
				case Part.Mur:
				{
					if (image is 0 or 4 or 6) return false;
					Modele m = Trouver('X', image == 1 ? 2 : image == 5 ? 4 : 3);
					if (m == null) return false;
					Matrix p = Matrix.CreateScale(m.Echelle) * place;
					if (image is 1 or 5) { Tracer(orig, soi, m, p, couleur, opacite); return true; }
					// La gueule s'ouvre et claque, chacune à son heure.
					Ranger(m);
					Vector3 ou = place.Translation + _oeil;
					float c = (float)(_temps % 3600.0) * 4.2f + (ou.X + ou.Z) * 0.21f, o = 0.5f + 0.5f * MathF.Sin(c + 0.55f * MathF.Sin(c));
					var poses = new Matrix[m.Sorte.Length];
					for (int i = 0; i < poses.Length; i++)
					{
						Vector3 g = m.Sorte[i] switch { Piece.MachoireHaut => new(0f, 0f, 3f + 17f * o), Piece.MachoireBas => new(0f, 0f, -4f - 19f * o), Piece.Langue => new(0f, 7f * MathF.Sin(c * 0.5f), 5f * MathF.Sin(c * 0.8f) + 5f * o), _ => Vector3.Zero };
						Matrix q = Matrix.CreateTranslation(-m.Pivot[i]) * Tourne(g) * Matrix.CreateTranslation(m.Pivot[i]);
						poses[i] = m.Parent[i] >= 0 ? q * poses[m.Parent[i]] : q * p;
					}
					for (int i = 0; i < m.Tranches.Length; i++) orig(soi, m.Fixe, i, m.Tranches[i] < 0 ? p : poses[m.Tranches[i]], couleur, opacite);
					return true;
				}
				default: return false;
			}
		}
		private static float _plie;
		private static uint _aileImage, _aileFige;

		private static void Tracer(OrigCorps orig, object soi, Modele m, Matrix p, Vector3 couleur, float opacite)
		{
			Ranger(m);
			for (int i = 0; i < m.Tranches.Length; i++) orig(soi, m.Fixe, i, p, couleur, opacite);
		}

		// Nos modèles regardent vers +X, ceux du jeu vers +Z.
		private static Matrix Face(float e) => new(0, 0, e, 0, 0, e, 0, 0, -e, 0, 0, 0, 0, 0, 0, 1);

		private static readonly HashSet<int> Pleins = new() { 50, 4, 13, 14, 15, 266, 222, 35, 36, 68, 125, 126, 134, 135, 136, 127, 128, 129, 130, 131, 262, 263, 264, 245, 246, 247, 248, 249, 370, 668, 439, 440, 636, 657, 392, 395 };

		private static void Corps(OrigCorps orig, object soi, object corps, int image, Matrix place, Vector3 couleur, float opacite)
		{
			if (corps != null && Reglages.Moi.Sculptures && Morceau(orig, soi, corps, image, in place, couleur, opacite)) return;
			if (corps != null && Reglages.Moi.Sculptures && Table.TryGetValue(corps, out Lien l) && l.M != null)
			{
				// Un boss sculpté est plein, même protégé (le jeu le rend alors à moitié transparent) ;
				// ceux qui jouent à disparaître (Duc, Cultiste, Cerveau, Squeletron) gardent leur fondu.
				if (l.Type == Patron.Id && Piece3D(10) is { } patron && PatronDessin.Dessiner(patron, place.Translation + _oeil, _oeil, couleur, opacite, (o, p, c, a) => orig(soi, patron.Corps, o, p, c, a))) return;
				float vraie = opacite;
				if (Pleins.Contains(l.Type)) opacite = l.Type is 370 or 439 or 440 or 266 or 35 ? Math.Min(1f, opacite / 0.55f) : 1f;
				long debut = System.Diagnostics.Stopwatch.GetTimestamp();
				try
				{
					Modele m = l.Deux != null && image >= l.Seuil ? l.Deux : l.M;
					Vector3 ou = place.Translation + _oeil;
					Suivi s = Suivre(l.Type, ou, Math.Max(1.8f, m.Rayon * m.Echelle / 20f));
					Vector3 devant = new Vector3(place.M31, 0f, place.M33) * (l.Familier ? -1f : 1f);
					if (devant.LengthSquared() > 1e-9f) devant.Normalize(); else devant = Vector3.UnitX;
					float taille = m.Haut * m.Echelle / 16f, loin = place.Translation.LengthSquared();
					if (s.Image != _image)
					{
						bool sauter = loin > (Performance.Econome ? 200f : 1600f) && (s.Faces != null || s.Places != null) && (_image + (uint)(s.Hasard * 97f)) % 3 != 0;
						if (!sauter)
						{
							Vivre(s, ou, devant, taille);
							Regarder(s, l, place.Translation, devant, taille);
							bool rouge = couleur.X > 1.02f && couleur.X > couleur.Y * 1.12f;
							if (rouge && s.Rougi == 0f) s.Touche = _temps;
							s.Rougi = rouge ? 1f : 0f;
							if (m.Lourd)
							{
								s.M = m;
								if (s.Places == null || s.Places.Length < m.Sorte.Length) s.Places = new Matrix[Math.Max(1, m.Sorte.Length)];
								Matrix vers = Vers3(m, l);
								Allure a = DeSuivi(s, m, m.Vole || l.Familier && l.Milieu);
								s.Tout = Placer(in a, in vers, false, s.Places);
							}
							else Remplir(s, m, l);
						}
						s.Image = _image;
					}
					s.Vu = _temps;
					Remplaces++;
					if (m.Lourd)
					{
						Ranger(m);
						Temps += System.Diagnostics.Stopwatch.GetElapsedTime(debut).TotalMilliseconds;
						if (s.M != m) return; // vient de changer de forme : à la prochaine image
						// Le jeu dessine d'abord la Reine « pour la profondeur seulement » : sa gelée cacherait alors son cristal.
						bool reine = l.Type == 657, trainee = reine && _ombre?.GetValue(soi) is true;
						if (trainee && Main.instance.GraphicsDevice.BlendState.ColorWriteChannels == ColorWriteChannels.None) return;
						for (int o = 0; o < m.Tranches.Length; o++)
						{
							bool gel = m.Tranches[o] >= 0 && m.Noms[m.Tranches[o]] == "gel";
							if (trainee && !gel) continue; // derrière une charge, seule la gelée laisse une traînée
							orig(soi, m.Fixe, o, (m.Tranches[o] < 0 ? s.Tout : s.Places[m.Tranches[o]]) * place, reine && gel ? couleur * Nacre() : m.Tranches[o] >= 0 && m.Noms[m.Tranches[o]].StartsWith("neon") ? Vector3.One : couleur, trainee ? vraie : opacite);
						}
						return;
					}
					Temps += System.Diagnostics.Stopwatch.GetElapsedTime(debut).TotalMilliseconds;
					orig(soi, s.Corps, 0, place, couleur, opacite);
					return;
				}
				catch (Exception e)
				{
					Table.Remove(corps);
					Table.Add(corps, new Lien());
					Defaut = e.ToString();
					Foueville.Moi.Logger.Warn("Sculpture abandonnée : " + e);
				}
			}
			orig(soi, corps, image, place, couleur, opacite);
		}

		// La gelée de la Reine change de reflet : rose, violet, bleu.
		private static Vector3 Nacre()
		{
			float t = (float)(_temps % 3600.0) * 0.55f;
			return new Vector3(0.93f + 0.13f * MathF.Sin(t), 0.95f + 0.1f * MathF.Sin(t + 2.1f), 1f + 0.06f * MathF.Sin(t + 4.2f));
		}

		// La tête suit le joueur quand il est près et devant ; un monstre à portée porte un coup.
		private static void Regarder(Suivi s, Lien l, Vector3 vers, Vector3 devant, float taille)
		{
			Vector3 d = -(vers + new Vector3(0f, l.Milieu ? taille * 0.3f : taille * 0.8f, 0f));
			float plat = MathF.Sqrt(d.X * d.X + d.Z * d.Z), dist = d.Length(), but = 0f, nuque = 0f;
			if (dist < 14f && plat > 0.3f)
			{
				float av = (d.X * devant.X + d.Z * devant.Z) / plat, dr = (-d.X * devant.Z + d.Z * devant.X) / plat, a = MathF.Atan2(dr, av);
				if (MathF.Abs(a) < 2f)
				{
					but = MathHelper.Clamp(-MathHelper.ToDegrees(a), -58f, 58f);
					nuque = MathHelper.Clamp(MathHelper.ToDegrees(MathF.Atan2(d.Y, plat)), -30f, 30f);
				}
			}
			s.Tete = Vers(s.Tete, but, 6f);
			s.Nuque = Vers(s.Nuque, nuque, 6f);
			if (l.Mechant && dist < 2.4f + taille * 0.45f && _temps - s.Coup > 1.05)
				s.Coup = _temps;
		}

		// Les créatures regardent vers +Z, les familiers vers -Z.
		private static Matrix Vers3(Modele m, Lien l)
		{
			float e = m.Echelle;
			return Matrix.CreateTranslation(0f, l.Milieu ? -m.Haut * 0.5f : 0f, 0f) * (l.Familier ? new Matrix(0, 0, -e, 0, 0, e, 0, 0, e, 0, 0, 0, 0, 0, 0, 1) : new Matrix(0, 0, e, 0, 0, e, 0, 0, -e, 0, 0, 0, 0, 0, 0, 1));
		}

		private static void Remplir(Suivi s, Modele m, Lien l)
		{
			GraphicsDevice g = Main.instance.GraphicsDevice;
			if (s.Corps == null || s.M != m || s.Faces.IsDisposed || ((Texture2D)Champ("Texture").GetValue(s.Corps)).IsDisposed)
			{
				s.Faces?.Dispose();
				s.M = m;
				s.Faces = new DynamicVertexBuffer(g, VertexPositionColorTexture.VertexDeclaration, m.N * 4, BufferUsage.WriteOnly);
				object c = Activator.CreateInstance(_corps, true);
				Champ("Vertices").SetValue(c, s.Faces);
				Champ("Texture").SetValue(c, m.Image());
				Champ("First").SetValue(c, new[] { 0 });
				Champ("Quads").SetValue(c, new[] { m.N });
				Champ("Height").SetValue(c, new[] { m.Haut * m.Echelle });
				Champ("HalfWidth").SetValue(c, m.Rayon * m.Echelle);
				Champ("Reach").SetValue(c, m.Rayon * m.Echelle * 1.25f);
				Champ("Plan").SetValue(c, (byte)5);
				Champ("FrameWidth").SetValue(c, m.L);
				Champ("FrameHeight").SetValue(c, m.H);
				s.Corps = c;
			}
			Matrix vers = Vers3(m, l);
			Allure a = DeSuivi(s, m, m.Vole || l.Familier && l.Milieu);
			int n = Poser(in a, in vers, false, float.MaxValue, ref s.Liste);
			s.Faces.SetData(s.Liste, 0, n, SetDataOptions.Discard);
		}

		private static void Dessin(OrigDessin orig, object soi, Mobs mobs, Shots tirs, PlayerBody.Pose moi, VoxelWorld w, Vector3 oeil, Vector3 main, Matrix vue, Matrix proj, Vector3 d, Vector3 f, float f0, float f1)
		{
			_oeil = oeil;
			if (_image != Main.GameUpdateCount)
			{
				_image = (uint)Main.GameUpdateCount;
				_temps = _montre.Elapsed.TotalSeconds;
				if (_temps > _menage)
				{
					_menage = _temps + 1.0;
					for (int i = _suivis.Count - 1; i >= 0; i--)
						if (_temps - _suivis[i].Vu > 3.0) { _suivis[i].Faces?.Dispose(); _suivis.RemoveAt(i); }
				}
			}
			orig(soi, mobs, tirs, moi, w, oeil, main, vue, proj, d, f, f0, f1);
			Portails.Dessiner(oeil, vue, proj, d);
		}

		// ---- Montures : la nôtre remplace le modèle du mod, pour soi et pour les autres joueurs.
		private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CartView, CartModel> _selles = new();

		private static bool Seller(CartView vue, Player j, Vector3 ou, Vector3 devant, bool sol, float plafond)
		{
			Modele m = Trouver('M', j.mount.Type);
			if (m == null || !Reglages.Moi.Sculptures)
				return false;
			_temps = _montre.Elapsed.TotalSeconds;
			Suivi s = Suivre(100000 + j.whoAmI, ou, 4f);
			Vivre(s, ou, devant, m.Haut * m.Echelle / 16f * 0.9f);
			s.Air = Vers(s.Air, sol ? 0f : 1f, 10f);
			s.Vu = _temps;
			Allure a = DeSuivi(s, m, m.Vole || !sol);
			a.Air = m.Vole || m.Flotte ? 0f : s.Air;
			float e = m.Echelle / 16f;
			int n = Poser(in a, Matrix.CreateScale(e), true, plafond, ref s.Liste);
			CartModel c = _selles.GetOrCreateValue(vue);
			c.Vertices = s.Liste;
			c.Quads = n / 4;
			vue.Model = c;
			vue.Texture = m.Image();
			vue.Forward = devant;
			vue.Base = ou;
			Remplaces++;
			return true;
		}

		private static bool Monture(OrigMonture orig, VoxelGame g, Player j, bool moi)
		{
			try
			{
				if (!j.mount.Cart && _ou.ContainsKey(('M', j.mount.Type)) && Reglages.Moi.Sculptures)
				{
					Vector3 d = g.Player.LookDirection;
					if (!moi && g.Player.GroundSpeed > 1f && !((PlayerBody)Jeu.Lire(g, "_selfBody")).Using(j)) d = g.Player.Velocity;
					d.Y = 0f;
					d = d.LengthSquared() > 1e-6f ? Vector3.Normalize(d) : Vector3.UnitX;
					var vue = (CartView)Jeu.Lire(g, "_cartView");
					if (Seller(vue, j, g.Player.Position + (moi ? d * 0.6f : Vector3.Zero), d, g.Player.OnGround || g.Player.InWater, moi ? 2.45f + g.Player.Mount.Lift - 0.9f : float.MaxValue))
					{
						EntityRenderer.Cart = vue;
						return true;
					}
				}
			}
			catch (Exception e) { Defaut = e.ToString(); }
			return orig(g, j, moi);
		}

		private static void MontureDe(OrigPoser orig, VoxelGame g, Player j, object nb, PlayerBody.Pose pose, bool bouge, float leve)
		{
			orig(g, j, nb, pose, bouge, leve);
			try
			{
				if (!j.mount.Cart && _ou.ContainsKey(('M', j.mount.Type)))
				{
					Vector3 d = pose.Facing; d.Y = 0f;
					var vue = (CartView)Jeu.Lire(nb, "Ride");
					Seller(vue, j, vue.Base, d.LengthSquared() > 1e-6f ? Vector3.Normalize(d) : Vector3.UnitZ, true, float.MaxValue);
				}
			}
			catch (Exception e) { Defaut = e.ToString(); }
		}
	}
}
