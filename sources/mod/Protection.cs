using System;
using System.Collections.Generic;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using TerraVoxel.Core;
using TerraVoxel.Net;
using TerraVoxel.Physics;
using TerraVoxel.World;

namespace Foueville
{
	// Bloque l'action du joueur, puis le bloc lui-même (bombes, etc.), puis ce que les autres joueurs envoient au serveur.
	public class Protection : ModSystem
	{
		private delegate void OrigInteract(VoxelGame jeu, bool creuse, bool utilise, bool construit, float dt, bool echange);
		private delegate bool OrigSetBlock(VoxelWorld monde, int x, int y, int z, byte id);
		private delegate bool OrigBreakTerrain(VoxelWorld monde, int x, int y, int z);
		private delegate bool OrigRemoveObject(VoxelWorld monde, int x, int y, int z, out ObjectRef retire);
		private delegate bool OrigPlaceObject(VoxelWorld monde, int sorte, int x, int y, int z, int face, ObjectMount pose);

		private static uint _dernierMessage;
		public static int Bloques;
		public static bool Chantier;

		public override void Load()
		{
			Brancher(typeof(VoxelGame), "Interact", Interact, typeof(bool), typeof(bool), typeof(bool), typeof(float), typeof(bool));
			Brancher(typeof(VoxelWorld), "SetBlock", SetBlock, typeof(int), typeof(int), typeof(int), typeof(byte));
			Brancher(typeof(VoxelWorld), "BreakTerrain", BreakTerrain, typeof(int), typeof(int), typeof(int));
			Brancher(typeof(VoxelWorld), "RemoveObjectAt", RemoveObject, typeof(int), typeof(int), typeof(int), typeof(ObjectRef).MakeByRefType());
			Brancher(typeof(VoxelWorld), "PlaceObject", PlaceObject, typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(ObjectMount));
			Brancher(typeof(NetServerCore), "Apply", Appliquer, typeof(int), typeof(SectionDiff));
			Brancher(typeof(Mobs), "NetUpdate", NetMobs, typeof(IReadOnlyList<NetMobPlayer>), typeof(float), typeof(float), typeof(bool), typeof(float), typeof(List<(int Who, int From, int To)>));
		}

		private delegate void OrigAppliquer(NetServerCore soi, int de, SectionDiff d);

		// Dernier rempart, côté hôte : ce qu'un joueur envoie dans le spawn est ignoré, sauf s'il héberge. Les portes restent utilisables.
		private static void Appliquer(OrigAppliquer orig, NetServerCore soi, int de, SectionDiff d)
		{
			if ((Etat.ZoneExiste || Factions.Toutes.Count > 0) && de >= 0 && de < 255 && Main.dedServ)
			{
				bool hote = Main.countsAsHostForGameplay[de] || de == Village.Batisseur;
				string id = Factions.IdDe(de);
				bool Zone(int x, int y, int z) => !hote && Etat.Protege((d.Cx << 4) + x, y, (d.Cz << 4) + z) || !hote && !Factions.PeutConstruire(id, (d.Cx << 4) + x, (d.Cz << 4) + z);
				bool Pres(SectionDiff.Thing a, SectionDiff.Thing b) => Math.Abs(a.X - b.X) <= 2 && Math.Abs(a.Z - b.Z) <= 2 && a.Y == b.Y;
				int n = d.Cells.RemoveAll(c => Zone(c.Index & 0xF, Column.ChunkBase(c.Chunk) + (c.Index >> 8 & 0xF), c.Index >> 4 & 0xF));
				var partis = d.Gone.ToArray();
				var poses = d.Added.ToArray();
				n += d.Gone.RemoveAll(t => Zone(t.X, t.Y, t.Z) && !Array.Exists(poses, a => Pres(a, t)));
				n += d.Added.RemoveAll(t => Zone(t.X, t.Y, t.Z) && !Array.Exists(partis, a => Pres(a, t)));
				if (n > 0)
					Foueville.Moi.Logger.Info($"Protection : {n} modifications refusées à {Main.player[de].name}");
			}
			orig(soi, de, d);
		}

		private delegate void OrigNet(Mobs m, IReadOnlyList<NetMobPlayer> joueurs, float demi, float haut, bool nuit, float dt, List<(int Who, int From, int To)> trajets);

		private static void NetMobs(OrigNet orig, Mobs m, IReadOnlyList<NetMobPlayer> joueurs, float demi, float haut, bool nuit, float dt, List<(int Who, int From, int To)> trajets)
		{
			Chasser(m);
			orig(m, joueurs, demi, haut, nuit, dt, trajets);
		}

		public override void PostUpdateEverything()
		{
			if (Jeu.Pret && Main.netMode == Terraria.ID.NetmodeID.SinglePlayer)
				Chasser(Jeu.G.Mobs);
		}

		// Aucun monstre dans le spawn. Les habitants, les petits animaux et les boss restent.
		private static void Chasser(Mobs m)
		{
			if (m == null || !Etat.Fonde || Chantier)
				return;
			for (int i = m.Count - 1; i >= 0; i--)
			{
				if (i >= m.Count)
					continue;
				Mob q = m[i];
				if ((m.KindAt(q.Kind).Flags & (MobFlags.Town | MobFlags.Critter | MobFlags.Boss)) == 0 && Etat.Protege((int)MathF.Floor(q.Position.X), (int)MathF.Floor(q.Position.Y), (int)MathF.Floor(q.Position.Z)))
				{
					m.Remove(q.Serial);
					Chasses++;
				}
			}
		}

		public static int Chasses;

		public static void Brancher(Type type, string nom, Delegate par, params Type[] args)
		{
			MonoModHooks.Add(Jeu.Methode(type, nom, args), par);
			Foueville.Moi.Logger.Info($"Branché sur {type.Name}.{nom}");
		}

		private static readonly FieldInfo Reseau = typeof(VoxelWorld).GetField("NetQuiet", Jeu.Tout);

		// NetQuiet : le jeu applique ce que l'hôte a déjà accepté. Il ne faut pas le bloquer, sinon les joueurs ne voient plus le même monde.
		private static bool Interdit(VoxelWorld w, int x, int y, int z) => !Chantier && !Admin.Batir && (Etat.Protege(x, y, z) || !Main.dedServ && !Factions.PeutConstruire(Identite.Moi, x, z)) && !(Reseau != null && (bool)Reseau.GetValue(w));

		private static void Interact(OrigInteract orig, VoxelGame jeu, bool creuse, bool utilise, bool construit, float dt, bool echange)
		{
			if (!Chantier && !Admin.Batir && (creuse || construit || echange) && (Etat.ZoneExiste || Factions.Toutes.Count > 0) && Vise(jeu, out string chez))
			{
				Item objet = Main.LocalPlayer.HeldItem;
				bool plein = objet != null && !objet.IsAir;
				bool arme = plein && objet.damage > 0 && objet.pick == 0 && objet.axe == 0 && objet.hammer == 0;
				bool pose = plein && (objet.createTile >= 0 || objet.createWall >= 0);
				if (creuse && !arme || construit && pose || echange)
					Prevenir(chez);
				creuse &= arme;
				construit = echange = false;
			}
			orig(jeu, creuse, utilise, construit, dt, echange);
		}

		private static bool Vise(VoxelGame jeu, out string chez)
		{
			chez = null;
			string id = Identite.Moi;
			if (jeu?.World == null || jeu.Player == null)
				return false;
			Vector3 oeil = jeu.Player.EyePosition, regard = jeu.Player.LookDirection;
			for (float d = 0f; d <= 8f; d += 0.25f)
			{
				var (x, y, z) = Jeu.Bloc(oeil + regard * d);
				if (Etat.Protege(x, y, z) || !Factions.PeutConstruire(id, x, z))
				{
					chez = Factions.Ici(x, z)?.Nom;
					return true;
				}
				if (jeu.World.IsSolid(x, y, z))
					return false;
			}
			return false;
		}

		private static void Prevenir(string chez)
		{
			Bloques++;
			if (Main.GameUpdateCount - _dernierMessage < 120)
				return;
			_dernierMessage = Main.GameUpdateCount;
			Ecran.Annoncer(chez == null ? "Le spawn est protégé : impossible de casser ou construire ici." : $"Territoire de {chez} : impossible de casser ou construire ici.");
		}

		private static bool SetBlock(OrigSetBlock orig, VoxelWorld monde, int x, int y, int z, byte id) => !Interdit(monde, x, y, z) && orig(monde, x, y, z, id);
		private static bool BreakTerrain(OrigBreakTerrain orig, VoxelWorld monde, int x, int y, int z) => !Interdit(monde, x, y, z) && orig(monde, x, y, z);
		private static bool PlaceObject(OrigPlaceObject orig, VoxelWorld monde, int sorte, int x, int y, int z, int face, ObjectMount pose) => !Interdit(monde, x, y, z) && orig(monde, sorte, x, y, z, face, pose);

		private static bool RemoveObject(OrigRemoveObject orig, VoxelWorld monde, int x, int y, int z, out ObjectRef retire)
		{
			if (Interdit(monde, x, y, z))
			{
				retire = default;
				return false;
			}
			return orig(monde, x, y, z, out retire);
		}
	}
}
