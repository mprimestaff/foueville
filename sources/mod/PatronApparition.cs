using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using TerraVoxel.World;

namespace Foueville
{
	// À chaque boss vaincu, le Grand Patron apparaît à tout le monde en hologramme géant et prévient : il compte les étages qui restent.
	public class PatronApparition : ModSystem
	{
		private static int _prevu, _dernier, _delai;
		private static bool _premier, _dur, _vu;
		private static long _quand;

		// Chez l'hôte : un boss vient de tomber.
		public static void Prevoir(int id, bool premier)
		{
			if (Main.netMode == NetmodeID.MultiplayerClient || id == Patron.Id) return;
			id = id switch { 126 => 125, 14 or 15 => 13, _ => id };
			if (!Repliques.Textes.ContainsKey("boss" + id) || _delai > 0 && id == _prevu || id == _dernier && Environment.TickCount64 - _quand < 20000) return;
			(_prevu, _premier, _delai, _dernier, _quand) = (id, premier, 300, id, Environment.TickCount64);
		}

		public override void ClearWorld() { (_delai, _dernier, _vu) = (0, 0, false); _t = -1f; }

		public override void PostUpdateEverything()
		{
			if (Main.netMode != NetmodeID.MultiplayerClient)
			{
				if (!_vu) (_vu, _dur) = (true, Main.hardMode);
				if (Main.hardMode && !_dur) Prevoir(113, true); // le mur de chair ne passe pas par le même chemin
				_dur = Main.hardMode;
				if (_delai > 0 && --_delai == 0) Lancer(_prevu, _premier);
			}
			if (Main.dedServ || _t < 0f || !Jeu.Pret) return;
			float avant = _t;
			_t += 1f / 60f;
			if (avant < 0.9f && _t >= 0.9f) foreach (string m in _dits) PatronScene.Dire(m, null, true);
			float coup = 1.2f + (Repliques.Duree(_dits[0]) is > 0f and var q ? q : 3f); // son mauvais coup tombe juste après sa première phrase
			if (avant < coup && _t >= coup) PatronFarces.Lancer(PatronFarces.Pour(_id));
			_frappe = Math.Clamp(1f - MathF.Abs(_t - coup + 0.1f) / 0.55f, 0f, 1f);
			if (_t > _duree) _t = -1f;
		}

		internal static string[] Texte(int id, bool premier)
		{
			int reste = Sceaux.Tous.Count(b => b.Id != Patron.Id && b.Id != id && !b.Battu() && b.Id != 266 && !(b.Id == 13 && id == 266));
			string un = premier ? "boss" + id : "encore" + Main.rand.Next(4);
			string deux = NPC.downedMoonlord || id == 398 ? Etat.PatronBattu ? "retraite" : "contrat" : "etage" + Math.Max(1, reste);
			return new[] { un, deux };
		}

		// Il apparaît pour dire autre chose que la mort d'un boss.
		public static void Annoncer(params string[] t)
		{
			if (Main.netMode == NetmodeID.Server) PatronScene.Envoyer(7, p => { p.Write(398); p.Write((byte)t.Length); foreach (string m in t) p.Write(m); });
			else if (Main.netMode == NetmodeID.SinglePlayer) Montrer(398, t);
		}

		private static void Lancer(int id, bool premier)
		{
			string[] t = Texte(id, premier);
			if (Main.netMode == NetmodeID.Server) PatronScene.Envoyer(7, p => { p.Write(id); p.Write((byte)t.Length); foreach (string m in t) p.Write(m); });
			else Montrer(id, t);
			if (id == 398 && premier) Factions.Dire(-1, "Le ciel gronde à côté du village...", new Color(236, 110, 255), true);
		}

		public static void Recevoir(BinaryReader r)
		{
			int id = r.ReadInt32();
			var t = new string[r.ReadByte()];
			for (int i = 0; i < t.Length; i++) t[i] = r.ReadString();
			Montrer(id, t);
		}

		// ---- Chez le joueur ----

		private static float _frappe, _t = -1f, _duree, _taille, _cap;
		private static int _id;
		private static string[] _dits = Array.Empty<string>();
		private static Vector3 _ou;
		private static readonly float[] _pose = new float[13];

		private static void Montrer(int id, string[] t)
		{
			if (!Jeu.Pret || PatronScene.EnFilm || Cinema.EnCours || CombatDuPatron.LePatron() != null) return;
			(_id, _dits, _t, _duree) = (id, t, 0f, 1.4f + t.Sum(m => (Repliques.Duree(m) is > 0f and var q ? q : Repliques.Dire(m, null).Length / 20f) + 0.5f) + 2.8f);
			Array.Clear(_pose);
			VoxelWorld w = Jeu.G.World;
			Vector3 moi = Jeu.Pos, vers = Jeu.G.Player.LookDirection;
			vers.Y = 0f;
			vers = vers.LengthSquared() < 0.01f ? Vector3.UnitZ : Vector3.Normalize(vers);
			bool Plein(Vector3 p) => w.IsSolid((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y), (int)MathF.Floor(p.Z));
			bool dehors = true;
			for (int y = 4; y < 70 && dehors; y++) dehors = !Plein(moi + Vector3.Up * y);
			if (dehors) (_ou, _taille) = (moi + vers * 64f + Vector3.Down * 15f, 4.4f); // immense, son buste sort de l'horizon
			else
			{
				// Sous terre : un petit hologramme, du côté où il y a de la place.
				float mieux = -1f;
				Vector3 la = vers;
				for (int i = 0; i < 12; i++)
				{
					float a = (i + 1) / 2 * (i % 2 == 0 ? 1f : -1f) * MathF.Tau / 12f, d = 0f;
					Vector3 v = Vector3.Transform(vers, Matrix.CreateRotationY(a));
					while (d < 8f && !Plein(moi + Vector3.Up * 1.5f + v * (d + 1f)) && !Plein(moi + Vector3.Up * 3.5f + v * (d + 1f))) d += 0.5f;
					if (d > mieux + 1f) (mieux, la) = (d, v);
				}
				(_ou, _taille) = (moi + la * Math.Max(2.5f, mieux - 1.5f), 0.34f);
			}
			_cap = MathF.Atan2(moi.X - _ou.X, -(moi.Z - _ou.Z));
			SoundEngine.PlaySound(new SoundStyle("Foueville/Sons/Monte") { Volume = 0.8f });
			SoundEngine.PlaySound(new SoundStyle("Foueville/Sons/Cloche") { Volume = 0.9f, Pitch = -0.3f });
			PatronScene.Secouer(0.7f);
		}

		// Un essai sans carte graphique, pour le banc.
		internal static void Placer(Vector3 ou, float taille, float cap, float t, int id) => (_ou, _taille, _cap, _t, _duree, _id) = (ou, taille, cap, t, 10f, id);
		internal static void Fin() => _t = -1f;

		private static object _dossier;
		// Pour certains boss, il change aussi le ciel, ou fait pleuvoir ses dossiers.
		private static void Decor(float h, Action<object, int, Matrix, Vector3> dessin)
		{
			if (_id is 113 or 636 or 398) dessin(PatronSalle.LeCiel(_id == 636 ? 1 : _id == 113 ? 2 : 0), 0, Matrix.CreateScale(1.02f), Vector3.One * Math.Min(Doux(0.6f, 1.8f, _t), 1f - Doux(_duree - 1.4f, _duree - 0.3f, _t)));
			if (_id is not (222 or 370 or 245 or 13)) return;
			_dossier ??= Vie.Corps(PatronDessin.Chemise(), 1f, new(24, 150, 200), new(52, 196, 244), new(246, 248, 255), new(236, 68, 255), new(150, 160, 190));
			for (int i = 0; i < 70; i++)
			{
				float a = i * 2.4f, r = 4f + i * 0.618f % 1f * 22f, y = 26f - (_t * (6f + i % 5) + i * 3.7f) % 40f;
				if (_t * (6f + i % 5) < i * 0.35f) continue;
				dessin(_dossier, 0, Matrix.CreateScale(1.1f) * Matrix.CreateRotationZ(h * 2f + i) * Matrix.CreateRotationX(h * 1.4f + i * 2f) * Matrix.CreateTranslation(MathF.Cos(a) * r, y, MathF.Sin(a) * r), Vector3.One);
			}
		}

		private static float Doux(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0f, 1f); return x * x * (3f - 2f * x); }

		public static void Peindre(Vector3 oeil, Action<object, int, Matrix, Vector3> dessin)
		{
			if (_t < 0f || Sculptures.Piece3D(10) is not { } m) return;
			float h = Main.GlobalTimeWrappedHourly, vient = Doux(0f, 1.3f, _t), part = Doux(_duree - 1f, _duree, _t), gros = m.Echelle / 16f * _taille;
			// Il tend le doigt, montre sa montre ou boit son café : cela dépend du boss.
			int geste = (_id % 4) switch { 0 => CombatDuPatron.Vire, 1 => CombatDuPatron.Arrive, 2 => CombatDuPatron.SolPiege, _ => CombatDuPatron.Pause };
			float u = (_t - 1f) % 4.2f;
			float[] but = PatronDessin.Viser(geste, geste == CombatDuPatron.Arrive ? 6.6f + Math.Max(0f, u) * 0.75f : Math.Max(0f, u), h);
			for (int i = 0; i < but.Length; i++) _pose[i] += (but[i] - _pose[i]) * (_t < 0.1f ? 1f : 0.10f);
			if (_frappe > 0f) { float[] poing = PatronDessin.Viser(CombatDuPatron.Poing, _frappe < 0.5f ? 0.8f : 1.2f, h); for (int i = 0; i < but.Length; i++) _pose[i] += (poing[i] - _pose[i]) * 0.35f; }
			_pose[8] -= 1.2f * vient; // penché vers nous
			if (_taille > 1f) Decor(h, dessin);
			float saut = MathF.Sin(h * 37f) * MathF.Sin(h * 5.3f) > 0.86f ? 0.5f * _taille : 0f; // l'image décroche par moments
			var av = new Vector3(MathF.Sin(_cap), 0f, -MathF.Cos(_cap));
			Vector3 co = Vector3.Cross(av, Vector3.Up), ou = _ou - oeil + Vector3.Up * ((vient - 1f) * 13f - part * 13f) * _taille + co * saut;
			ou += Vector3.Up * 0.25f * _taille * MathF.Sin(h * 1.1f);
			Matrix monde = Matrix.CreateScale(gros, gros * (1f - 0.9f * part * part), gros) * new Matrix(av.X, av.Y, av.Z, 0, 0, 1, 0, 0, co.X, co.Y, co.Z, 0, ou.X, ou.Y, ou.Z, 1);
			Matrix[] places = PatronDessin.Placer(m.Noms, m.Pivots, m.Parents, _pose, h, monde);
			float trouble = Math.Max(1f - vient, part);
			for (int o = 0; o < m.Tranches.Length; o++)
			{
				int k = m.Tranches[o];
				if (k < 0) continue;
				string n = m.Noms[k];
				if (MathF.Sin(h * (23f + k % 5) + k * 2.1f) < -0.985f + trouble * 1.1f) continue; // des morceaux sautent quand l'image arrive ou s'en va
				float bande = 0.88f + 0.12f * MathF.Sin(h * 9f - k * 0.7f);
				dessin(m.Corps, o, places[k], n.StartsWith("neon") ? new Vector3(1.35f) * bande : new Vector3(0.95f, 1.75f, 2.5f) * bande);
			}
		}
	}
}
