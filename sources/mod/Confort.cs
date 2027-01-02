using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;
using TerraVoxel.Core;
using TerraVoxel.Net.Game;
using TerraVoxel.Physics;
using TerraVoxel.Rendering;
using TerraVoxel.World;

namespace Foueville
{
	// Les petits gestes qu'on attend en venant de Minecraft : zoom, clic molette, réassort, nom de ce qu'on vise, liste des joueurs, repères et nuit passée à dormir.
	public class Confort : ModSystem
	{
		private delegate void OrigLunette(VoxelGame j, Player p, bool joue, ref bool bouton, float dt);
		private delegate void HookLunette(OrigLunette orig, VoxelGame j, Player p, bool joue, ref bool bouton, float dt);

		private static ModKeybind _zoom, _liste;
		private static FieldInfo _lentille, _vise, _surBloc, _surObjet, _objet;
		private static MethodInfo _itemBloc, _itemObjet, _nomBete, _versEcran;
		private static float _loupe = 1f;
		private static int _dormeurs;
		private static bool _nuitRapide;
		private static bool _panne;
		public static bool EssaiZoom, EssaiListe; // banc d'essai
		public static int EssaiDort;

		public override void Load()
		{
			_zoom = KeybindLoader.RegisterKeybind(Mod, "Zoom", "X");
			_liste = KeybindLoader.RegisterKeybind(Mod, "ListeJoueurs", "Tab");
			if (Main.dedServ) return;
			Type g = typeof(VoxelGame), h = g.Assembly.GetType("TerraVoxel.Core.HouseItems", true);
			_lentille = Champ(g, "_scopeLens"); _vise = Champ(g, "_target"); _surBloc = Champ(g, "_hasTarget"); _surObjet = Champ(g, "_hasObjectTarget"); _objet = Champ(g, "_objectTarget");
			_itemBloc = Jeu.Methode(h, "ItemOf", typeof(byte));
			_itemObjet = Jeu.Methode(h, "ItemOf", typeof(ObjectRef));
			_nomBete = Jeu.Methode(g, "CreatureName", typeof(Mob), typeof(int));
			_versEcran = Jeu.Methode(g, "ToScreen", typeof(Vector3), typeof(Vector2).MakeByRefType());
			Protection.Brancher(g, "UpdateScope", (HookLunette)Lunette, typeof(Player), typeof(bool), typeof(bool).MakeByRefType(), typeof(float));
		}

		private static FieldInfo Champ(Type t, string n) => t.GetField(n, Jeu.Tout) ?? throw new Exception($"3D Terraria a changé : {t.Name}.{n} est introuvable.");

		public override void Unload() => _zoom = _liste = null;

		// ---- Zoom : la molette de la souris reste libre, la souris ralentit toute seule ----

		private static void Lunette(OrigLunette orig, VoxelGame j, Player p, bool joue, ref bool bouton, float dt)
		{
			orig(j, p, joue, ref bouton, dt);
			float but = joue && !Main.drawingPlayerChat && (_zoom.Current || EssaiZoom) ? 4f : 1f;
			_loupe = MathF.Abs(but - _loupe) < 0.02f ? but : MathHelper.Lerp(_loupe, but, 1f - MathF.Exp(-16f * dt));
			if (_loupe > 1.01f) _lentille.SetValue(j, MathF.Max(_loupe, (float)_lentille.GetValue(j)));
		}

		// ---- Clic molette : prendre en main le bloc ou le meuble visé, s'il est dans le sac ----

		public override void PostUpdateInput()
		{
			if (!Main.dedServ && Main.HealthBarDrawSettings == 1) Main.HealthBarDrawSettings = 2; // la vie des monstres se lit au-dessus d'eux
			if (Main.dedServ || Main.gameMenu || !Jeu.Pret || Main.drawingPlayerChat || Saisie.Ouverte || Main.LocalPlayer.dead || !PlayerInput.Triggers.JustPressed.MouseMiddle) return;
			if (!Fenetres.Menu) { Choisir(ItemVise()); return; }
			if (!Inventaire.Ouvert || !Main.mouseItem.IsAir) return;
			if (Main.LocalPlayer.chest != -1 && Main.mouseY < Main.screenHeight / 2) ItemSorting.SortChest();
			else ItemSorting.SortInventory();
			Recipe.FindRecipes();
			Terraria.Audio.SoundEngine.PlaySound(SoundID.Grab);
		}

		public static int ItemVise()
		{
			VoxelGame g = Jeu.G;
			if ((bool)_surObjet.GetValue(g)) return (int)_itemObjet.Invoke(null, new[] { _objet.GetValue(g) });
			if (!(bool)_surBloc.GetValue(g)) return 0;
			var r = (RaycastHit)_vise.GetValue(g);
			byte b = g.World.GetBlock(r.X, r.Y, r.Z);
			return b == 0 ? 0 : (int)_itemBloc.Invoke(null, new object[] { b });
		}

		public static void Choisir(int type)
		{
			Player j = Main.LocalPlayer;
			if (type <= 0 || j.itemAnimation > 0) return;
			int i = Array.FindIndex(j.inventory, 0, 50, o => !o.IsAir && o.type == type);
			if (i < 0) return;
			if (i >= 10)
			{
				int place = j.HeldItem.IsAir && j.selectedItem < 10 ? j.selectedItem : Array.FindIndex(j.inventory, 0, 10, o => o.IsAir);
				if (place < 0) place = Math.Min(j.selectedItem, 9);
				Reassort.Echanger(j, i, place);
				i = place;
			}
			j.selectedItem = i;
			Terraria.Audio.SoundEngine.PlaySound(SoundID.MenuTick);
		}

		// ---- Dormir : un tiers des joueurs suffit, et la nuit passe vite ----

		public override void PostUpdatePlayers()
		{
			if (Main.gameMenu) return;
			int n = Main.CurrentFrameFlags.SleepingPlayersCount + EssaiDort, actifs = 0;
			foreach (Player p in Main.ActivePlayers) if (!p.dead && !p.ghost) actifs++;
			int faut = Math.Max(1, (actifs + 2) / 3);
			_nuitRapide = !Main.dayTime && n >= faut;
			if (_nuitRapide) Main.CurrentFrameFlags.SleepingPlayersCount = Main.CurrentFrameFlags.ActivePlayersCount;
			if (n != _dormeurs && !Main.dedServ && Main.netMode == NetmodeID.MultiplayerClient && n > 0 && !Main.dayTime)
				Ecran.Annoncer(_nuitRapide ? "La nuit passe..." : $"{n} joueur{(n > 1 ? "s dorment" : " dort")}, il en faut {faut}");
			_dormeurs = n;
		}

		public override void ModifyTimeRate(ref double temps, ref double terrain, ref double evenements)
		{
			if (_nuitRapide && !Main.dayTime) temps *= 8;
		}

		// ---- À l'écran ----

		public static void Dessiner(SpriteBatch sb)
		{
			if (_panne) return;
			try
			{
				if (Reglages.Moi.ReperesEcran) Reperes(sb);
				Humeur.Ecrire(sb); Ascenseurs.Ecrire(sb); Failles.Ecrire(sb); Rachat.Ecrire(sb);
				if ((_liste.Current || EssaiListe) && !Main.drawingPlayerChat) { Joueurs(sb); return; }
				if (Reglages.Moi.NomVise && !Ecran.F3 && !Jeu.BossPresent) Vise(sb);
			}
			catch (Exception e) { _panne = true; Foueville.Moi.Logger.Warn("Confort : " + e); }
		}

		private static Mob BeteVisee(out MobKind sorte)
		{
			sorte = default;
			VoxelGame g = Jeu.G;
			Vector3 o = g.Player.EyePosition;
			var rayon = new Ray(o, g.Player.LookDirection);
			float loin = 24f;
			if ((bool)_surBloc.GetValue(g)) loin = MathF.Min(loin, ((RaycastHit)_vise.GetValue(g)).Distance);
			Mob mieux = null;
			for (int i = 0; i < g.Mobs.Count; i++)
			{
				Mob m = g.Mobs[i];
				if (m.Dead || m.Life <= 0 || Vector3.DistanceSquared(m.Position, o) > 900f) continue;
				MobKind k = g.Mobs.KindOf(m);
				float l = k.HalfWidth * m.Scale, h = k.Height * m.Scale;
				float? d = rayon.Intersects(new BoundingBox(m.Position - new Vector3(l, 0f, l), m.Position + new Vector3(l, h, l)));
				if (d is { } dd && dd < loin) (loin, mieux, sorte) = (dd, m, k);
			}
			return mieux;
		}

		private static void Vise(SpriteBatch sb)
		{
			if (Rachat.Musique > 0) return; // la barre de la fontaine prend cette place
			string nom = null, dessous = null;
			Item icone = null;
			if (BeteVisee(out MobKind k) is { } bete)
			{
				nom = (string)_nomBete.Invoke(Jeu.G, new object[] { bete, k.Id });
				dessous = $"Vie : {bete.Life}";
			}
			else if (ItemVise() is int type and > 0)
			{
				icone = ContentSamples.ItemsByType[type];
				nom = icone.Name;
				int n = Main.LocalPlayer.inventory.Take(50).Where(o => !o.IsAir && o.type == type).Sum(o => o.stack);
				if (n > 0) dessous = $"Tu en as {n}";
			}
			if (string.IsNullOrWhiteSpace(nom)) return;
			int l = (int)Math.Max(Dessin.Large(nom, 0.95f), dessous == null ? 0 : Dessin.Large(dessous, 0.78f)) + (icone != null ? 74 : 32), y = 10;
			if (Factions.Mienne is { } moi && Factions.Guerres.Any(g => g.Concerne(moi.Nom))) y = 58;
			var r = new Rectangle((Main.screenWidth - l) / 2, y, l, dessous == null ? 38 : 52);
			Dessin.Panneau(sb, r, 0.88f);
			int x = r.X + 16;
			if (icone != null)
			{
				Main.instance.LoadItem(icone.type);
				Ecran.Objet(sb, icone, new Rectangle(r.X + 8, r.Center.Y - 24, 48, 48), nombre: false);
				x = r.X + 58;
			}
			Dessin.Texte(sb, nom, x, r.Y + 8, null, 0.95f);
			if (dessous != null) Dessin.Texte(sb, dessous, x, r.Y + 29, new Color(211, 218, 255), 0.78f);
		}

		private static void Joueurs(SpriteBatch sb)
		{
			var tous = Main.player.Where(p => p.active).OrderBy(p => p.whoAmI != Main.myPlayer).ThenBy(p => p.name).Take(40).ToList();
			int col = (tous.Count + 9) / 10, w = 330, h = Math.Min(10, tous.Count) * 34;
			var r = new Rectangle((Main.screenWidth - col * w - 28) / 2, 54, col * w + 28, h + 62);
			Dessin.Panneau(sb, r, 0.95f);
			Dessin.Texte(sb, "Foueville", r.Center.X, r.Y + 13, Jeu.Or, 1.1f, 0.5f);
			for (int i = 0; i < tous.Count; i++)
			{
				Player p = tous[i];
				var c = new Rectangle(r.X + 14 + i / 10 * w, r.Y + 46 + i % 10 * 34, w - 6, 30);
				Dessin.Rond(sb, c, Dessin.Bord * 0.6f);
				Faction f = Factions.Toutes.Values.FirstOrDefault(x => x.Membres.ContainsValue(p.name));
				if (f != null) Dessin.Plein(sb, new Rectangle(c.X + 8, c.Y + 7, 5, 16), f.Couleur);
				Dessin.Texte(sb, p.name, c.X + 20, c.Y + 5, p.dead ? new Color(150, 150, 165) : Main.countsAsHostForGameplay[p.whoAmI] ? Jeu.Or : Color.White, 0.9f);
				string bout = p.whoAmI == Main.myPlayer ? "toi" : p.dead ? "mort" : f != null && f == Factions.Mienne && Jeu.PosDe(p.whoAmI) is { } q ? (int)Vector3.Distance(q, Jeu.Pos) + " blocs" : f?.Nom ?? "";
				Dessin.Texte(sb, bout, c.Right - 10, c.Y + 7, new Color(190, 200, 240), 0.78f, 1f);
			}
		}

		// Où un point du monde tombe à l'écran, s'il est devant nous.
		public static Vector2? VersEcran(Vector3 p)
		{
			object[] a = { p, null };
			return _versEcran != null && (bool)_versEcran.Invoke(Jeu.G, a) ? (Vector2)a[1] : null;
		}

		private static void Reperes(SpriteBatch sb)
		{
			foreach (var (nom, p, c) in Voyages.Local.Reperes)
			{
				float d = Vector3.Distance(p, Jeu.Pos);
				if (d < 6f) continue;
				// Au-delà de 60 blocs le point reste dans la bonne direction, mais on le ramène dans le champ de la caméra.
				Vector3 oeil = Jeu.G.Player.EyePosition, v = p + new Vector3(0f, 2f, 0f) - oeil;
				if (d > 60f) v *= 60f / v.Length();
				object[] a = { oeil + v, null };
				if (!(bool)_versEcran.Invoke(Jeu.G, a)) continue;
				var e = (Vector2)a[1];
				if (e.X < 30 || e.Y < 30 || e.X > Main.screenWidth - 30 || e.Y > Main.screenHeight - 120) continue;
				bool regarde = Math.Abs(e.X - Main.screenWidth / 2f) < 60f;
				string t = d >= 1000f ? $"{d / 1000f:0.0} km" : $"{(int)d} m";
				var b = new Rectangle((int)e.X - 5, (int)e.Y - 5, 10, 10);
				Dessin.Rond(sb, new Rectangle(b.X - 3, b.Y - 3, 16, 16), Dessin.Bord * 0.8f);
				Dessin.Rond(sb, b, c, 2);
				Dessin.Texte(sb, regarde ? $"{nom} ({t})" : nom, e.X, e.Y + 9, Color.Lerp(c, Color.White, 0.45f), regarde ? 1f : 0.88f, 0.5f);
			}
		}
	}

	// Quand la pile en main se termine, une autre pile du sac prend sa place.
	public class Reassort : ModPlayer
	{
		private int _case, _type, _jete;

		public override void PostUpdate()
		{
			if (Player.whoAmI != Main.myPlayer || Main.dedServ || !Jeu.Pret) return;
			if (PlayerInput.Triggers.Current.Throw) _jete = 20; else if (_jete > 0) _jete--;
			int s = Player.selectedItem;
			Item o = Player.inventory[s];
			bool finie = Reglages.Moi.Reassort && s == _case && s < 10 && o.IsAir && _type > 0 && _jete == 0 && !Player.dead && !Main.playerInventory && Main.mouseItem.IsAir;
			if (finie)
			{
				int i = Array.FindIndex(Player.inventory, 10, 40, x => !x.IsAir && x.type == _type);
				if (i >= 0) Echanger(Player, i, s);
			}
			o = Player.inventory[s];
			(_case, _type) = (s, !o.IsAir && o.consumable ? o.type : 0);
		}

		internal static void Echanger(Player j, int a, int b)
		{
			(j.inventory[a], j.inventory[b]) = (j.inventory[b], j.inventory[a]);
			if (Main.netMode == NetmodeID.MultiplayerClient)
			{
				NetMessage.SendData(MessageID.SyncEquipment, -1, -1, null, j.whoAmI, a);
				NetMessage.SendData(MessageID.SyncEquipment, -1, -1, null, j.whoAmI, b);
			}
			Recipe.FindRecipes();
		}
	}

	// Messages privés. Le serveur vérifie l'expéditeur et relaie.
	public static class Prive
	{
		private static int _dernier = -1;
		public static int Dernier => _dernier;
		public static bool NonLu;
		public static void Ouvrir(int j) => Saisie.Demander("Message à " + Main.player[j].name, "Lui seul le verra.", 200, t => { if (Main.player[j].active) Partir(j, t); });

		public static void Envoyer(string[] a)
		{
			if (a.Length < 2) { Jeu.Dire("/msg <joueur> <message>", Jeu.Rouge); return; }
			Player j = Main.player.FirstOrDefault(p => p.active && p.whoAmI != Main.myPlayer && p.name.StartsWith(a[0], StringComparison.OrdinalIgnoreCase));
			if (j == null) Jeu.Dire("Joueur introuvable : " + a[0], Jeu.Rouge);
			else Partir(j.whoAmI, string.Join(" ", a.Skip(1)));
		}

		public static void Repondre(string[] a)
		{
			if (_dernier < 0 || !Main.player[_dernier].active) Jeu.Dire("Personne ne t'a écrit.", Jeu.Rouge);
			else if (a.Length == 0) Jeu.Dire("/r <message>", Jeu.Rouge);
			else Partir(_dernier, string.Join(" ", a));
		}

		private static void Partir(int a, string t)
		{
			if (t.Length > 200) t = t[..200];
			_dernier = a;
			Paquet(a, t).Send();
			Jeu.Dire($"[à {Main.player[a].name}] {t}", Rose);
		}

		private static readonly Color Rose = new(232, 170, 240);

		private static ModPacket Paquet(int qui, string t)
		{
			ModPacket p = Foueville.Moi.GetPacket();
			p.Write((byte)11); p.Write((byte)qui); p.Write(t);
			return p;
		}

		public static void Recevoir(BinaryReader r, int de)
		{
			int qui = r.ReadByte();
			string t = r.ReadString();
			if (Main.netMode == NetmodeID.Server)
			{
				if (t.Length > 200 || !Main.player[qui].active) return;
				if (Admin.EstMuet(de)) Factions.Dire(de, "Tu es muet pour l'instant.", Jeu.Rouge);
				else Paquet(de, t).Send(qui);
				return;
			}
			_dernier = qui;
			NonLu = true;
			Jeu.Dire($"[{Main.player[qui].name}] {t}   (touche {Clavier.Touche("Foueville/MenuJeu")} pour répondre)", Rose);
			Terraria.Audio.SoundEngine.PlaySound(SoundID.MenuTick);
		}
	}

	public class CmdMsg : CommandeSimple { public override bool IsCaseSensitive => true; public override string Command => "msg"; public override string Usage => "/msg <joueur> <message>"; public override string Description => "Écrire à un seul joueur"; protected override void Faire(string[] a) => Prive.Envoyer(a); }
	public class CmdR : CommandeSimple { public override bool IsCaseSensitive => true; public override string Command => "r"; public override string Usage => "/r <message>"; public override string Description => "Répondre au dernier message privé"; protected override void Faire(string[] a) => Prive.Repondre(a); }
	public class CmdRepere : CommandeSimple { public override bool IsCaseSensitive => true; public override string Command => "repere"; public override string Usage => "/repere <nom> | /repere suppr <nom>"; public override string Description => "Marquer l'endroit où tu es"; protected override void Faire(string[] a) => Voyages.Local.Repere(a); }
	public class CmdAide : CommandeSimple
	{
		public override string Command => "aide";
		public override string Description => "Les touches et les commandes";
		protected override void Faire(string[] a) { MenuJeu.Aller(6); if (Fenetres.Ouverte != Fenetres.Sorte.Menu) Fenetres.Ouvrir(Fenetres.Sorte.Menu); }

	}
}
