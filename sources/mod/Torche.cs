using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using Terraria.UI;
using TerraVoxel.Core;
using TerraVoxel.Rendering;

namespace Foueville
{
	// La deuxième main : une case pour une pile de torches. Elle éclaire, on la voit dans la main gauche, et le clic droit la pose quand on tient un outil.
	public class SecondeMain : ModPlayer
	{
		public Item Objet = new();
		public int Vue; // ce que les autres joueurs voient

		public static SecondeMain Local => Main.LocalPlayer.GetModPlayer<SecondeMain>();
		public static bool Accepte(Item o) => o != null && !o.IsAir && ItemID.Sets.Torches[o.type];
		public int Type => Player.whoAmI == Main.myPlayer ? Objet.IsAir ? 0 : Objet.type : Vue;

		public override void Initialize() => (Objet, Vue) = (new Item(), 0);
		public override void SaveData(TagCompound t) { if (!Objet.IsAir) t["secondeMain"] = ItemIO.Save(Objet); }
		public override void LoadData(TagCompound t) { if (t.TryGet("secondeMain", out TagCompound o)) Objet = ItemIO.Load(o); }

		// Une torche ordinaire s'éteint sous l'eau.
		public bool Allumee
		{
			get
			{
				int t = Type;
				if (t <= 0 || !ContentSamples.ItemsByType.TryGetValue(t, out Item o)) return false;
				bool mouille = Player.whoAmI == Main.myPlayer && Jeu.Pret ? Torche.Eteinte(o) : Player.wet && o.noWet && !ItemID.Sets.WaterTorches[t];
				return !mouille;
			}
		}

		public override void PostUpdateEquips()
		{
			if (Main.dedServ || Player.dead || Type <= 0 || !Allumee) return;
			Item o = ContentSamples.ItemsByType[Type];
			Lighting.AddLight((int)(Player.Center.X / 16f), (int)(Player.Center.Y / 16f), o.createTile == TileID.Torches ? o.placeStyle : 0, 1f);
		}

		// Une pile finie est remplacée par une autre pile du sac.
		private int _type;
		public override void PostUpdate()
		{
			if (Player.whoAmI != Main.myPlayer || Main.dedServ) return;
			if (Objet.IsAir && _type > 0 && Reglages.Moi.Reassort && !Main.playerInventory)
			{
				int i = Array.FindIndex(Player.inventory, 10, 40, x => !x.IsAir && x.type == _type);
				if (i >= 0) { Objet = Player.inventory[i]; Player.inventory[i] = new Item(); }
				_type = 0;
			}
			if (!Objet.IsAir) _type = Objet.type;
			else if (Main.playerInventory) _type = 0;
		}

		// ---- En ligne ----

		public override void CopyClientState(ModPlayer copie) => ((SecondeMain)copie).Vue = Type;
		public override void SendClientChanges(ModPlayer avant) { if (((SecondeMain)avant).Vue != Type) Envoyer(-1, -1); }
		public override void SyncPlayer(int a, int de, bool nouveau) => Envoyer(a, de);

		private void Envoyer(int a, int sauf)
		{
			ModPacket p = Foueville.Moi.GetPacket();
			p.Write((byte)21); p.Write((byte)Player.whoAmI); p.Write(Type);
			p.Send(a, sauf);
		}

		public static void Recevoir(BinaryReader r, int de)
		{
			int qui = r.ReadByte(), type = r.ReadInt32();
			if (Main.netMode == NetmodeID.Server) qui = de; // chacun ne change que la sienne
			if (qui >= Main.maxPlayers || qui == Main.myPlayer && !Main.dedServ) return;
			if (type < 0 || type >= ItemLoader.ItemCount || type > 0 && !ItemID.Sets.Torches[type]) type = 0;
			SecondeMain m = Main.player[qui].GetModPlayer<SecondeMain>();
			m.Vue = type;
			if (Main.netMode == NetmodeID.Server) m.Envoyer(-1, de);
		}

		// ---- La case ----

		public static void Case(SpriteBatch sb, int x, int y, int c)
		{
			SecondeMain m = Local;
			bool survol = new Rectangle(x, y, c, c).Contains(Main.mouseX, Main.mouseY) && !Terraria.GameInput.PlayerInput.IgnoreMouseInterface;
			if (survol)
			{
				Main.LocalPlayer.mouseInterface = true;
				if (Main.mouseLeft && Main.mouseLeftRelease) m.Clic();
				else if (Main.mouseRight && Main.mouseRightRelease && Main.mouseItem.IsAir && !m.Objet.IsAir) // la moitié de la pile
				{
					Main.mouseItem = m.Objet.Clone();
					Main.mouseItem.stack = (m.Objet.stack + 1) / 2;
					if ((m.Objet.stack -= Main.mouseItem.stack) <= 0) m.Objet.TurnToAir();
					Bruit();
				}
			}
			ItemSlot.Draw(sb, ref m.Objet, ItemSlot.Context.InventoryItem, new Vector2(x, y));
			if (m.Objet.IsAir)
			{
				Main.instance.LoadItem(ItemID.Torch);
				Texture2D t = TextureAssets.Item[ItemID.Torch].Value;
				sb.Draw(t, new Vector2(x + c / 2f, y + c / 2f), null, Color.White * 0.22f, 0f, t.Size() / 2f, 1.5f, SpriteEffects.None, 0f);
			}
			if (!survol) return;
			if (m.Objet.IsAir) Inventaire.Bulle("Seconde main : une torche");
			else if (Main.mouseItem.IsAir) { Main.HoverItem = m.Objet.Clone(); Main.hoverItemName = m.Objet.Name; }
		}

		private void Clic()
		{
			Main.mouseLeftRelease = false;
			Item s = Main.mouseItem;
			if (s.IsAir && Objet.IsAir || !s.IsAir && !Accepte(s)) return;
			if (s.IsAir && ItemSlot.ShiftInUse) Objet = Player.GetItem(Player.whoAmI, Objet, GetItemSettings.InventoryEntityToPlayerInventorySettings);
			else if (!s.IsAir && !Objet.IsAir && s.type == Objet.type && Objet.stack < Objet.maxStack)
			{
				int n = Math.Min(s.stack, Objet.maxStack - Objet.stack);
				Objet.stack += n;
				if ((s.stack -= n) <= 0) s.TurnToAir();
			}
			else (Main.mouseItem, Objet) = (Objet, s);
			Objet ??= new Item();
			Bruit();
		}

		private static void Bruit() { Main.mouseLeftRelease = Main.mouseRightRelease = false; SoundEngine.PlaySound(SoundID.Grab); Recipe.FindRecipes(); }
	}

	public static class Torche
	{
		// Cherche tout de suite ce dont on a besoin dans 3D Terraria : mieux vaut le savoir au chargement qu'en pleine partie.
		public static void Preparer()
		{
			_poser = Jeu.Methode(typeof(VoxelGame), "PlaceHeldObject", typeof(Item));
			_tenue = Jeu.Methode(typeof(VoxelGame), "HoldOf", typeof(Item));
			_repos = Jeu.Methode(typeof(VoxelGame), "get_Resting").CreateDelegate<Func<VoxelGame, bool>>();
			_eteinte = Jeu.Methode(typeof(LiquidRules), "PutOut", typeof(Item)).CreateDelegate<Func<Item, bool>>();
			(_pris, _attente, _elan) = (typeof(VoxelGame).GetField("_rightUsed", Jeu.Tout), typeof(VoxelGame).GetField("_placeCooldown", Jeu.Tout), typeof(VoxelGame).GetField("_swing", Jeu.Tout));
			_mains = typeof(EntityRenderer).GetField("InHands", Jeu.Tout);
			foreach (var (n, f) in new[] { ("_rightUsed", _pris), ("_placeCooldown", _attente), ("_swing", _elan), ("InHands", _mains) })
				if (f == null) Foueville.Moi.Logger.Warn("Seconde main : " + n + " est introuvable dans 3D Terraria.");
		}

		// ---- Poser au clic droit, quand la main droite tient un outil, une épée ou rien ----

		private static bool _droit;
		private static float _geste = -1f, _basse = 1f;
		private static int _montree;
		private static MethodInfo _poser, _tenue;
		private static FieldInfo _pris, _attente, _elan;

		private static bool Libre(Item o) => o == null || o.IsAir || o.createTile < 0 && o.createWall <= 0 && (o.pick > 0 || o.axe > 0 || o.hammer > 0 || o.damage > 0 && o.useStyle == ItemUseStyleID.Swing && o.CountsAsClass(DamageClass.Melee) && !ItemID.Sets.ItemsThatAllowRepeatedRightClick[o.type] && !ItemLoader.AltFunctionUse(o, Main.LocalPlayer));

		public static void Poser(VoxelGame g, bool creuse, bool droit)
		{
			bool appui = droit && !_droit;
			_droit = droit;
			if (!appui || creuse || Main.playerInventory || Main.LocalPlayer.dead) return;
			SecondeMain m = SecondeMain.Local;
			if (!SecondeMain.Accepte(m.Objet) || !Libre(Main.LocalPlayer.HeldItem)) return;
			if (_pris?.GetValue(g) is true || _attente?.GetValue(g) is > 0f) return; // ce clic a déjà servi : porte, coffre, villageois
			object elan = _elan?.GetValue(g);
			if (_poser.Invoke(g, new object[] { m.Objet }) is not true) return;
			_elan?.SetValue(g, elan); // c'est l'autre main qui bouge
			_attente?.SetValue(g, 0.2f);
			_geste = 0f;
		}

		// ---- En vue normale ----

		private static Func<Item, bool> _eteinte;
		private static Func<VoxelGame, bool> _repos;
		public static bool Eteinte(Item o) => _eteinte(o);
		private static bool Repos(VoxelGame g) => _repos(g);

		private static uint _image;
		public static (int Objet, HeldHold Tenue, HeldMotion Geste)? EnMain(in HeldMotion droite)
		{
			if (!Jeu.Pret || Main.gameMenu) return null;
			VoxelGame g = Jeu.G;
			SecondeMain m = SecondeMain.Local;
			int veut = g.Camera != VoxelGame.CameraMode.FirstPerson || Repos(g) || Main.LocalPlayer.dead || !m.Allumee ? 0 : m.Type;
			if (_image != Main.GameUpdateCount)
			{
				float dt = Math.Min(Main.GameUpdateCount - _image, 4u) / 60f;
				_image = Main.GameUpdateCount;
				if (veut != _montree) { _basse += dt * 8f; if (_basse >= 1f || _montree == 0) (_montree, _basse) = (veut, 1f); }
				else _basse = Math.Max(0f, _basse - dt * 7f);
				if (_geste >= 0f && (_geste += dt * 4.5f) >= 1f) _geste = -1f;
			}
			if (_montree <= 0 || g.Camera != VoxelGame.CameraMode.FirstPerson) return null;
			HeldMotion h = droite;
			(h.Swing, h.Amount, h.Eat, h.Stroke, h.Size, h.Lowered, h.LeftHand) = (Math.Max(0f, _geste), 0.7f, 0f, default, 1f, Math.Clamp(_basse, 0f, 1f), !droite.LeftHand);
			return (_montree, (HeldHold)_tenue.Invoke(null, new object[] { ContentSamples.ItemsByType[_montree] }), h);
		}

		// ---- Dans la main du personnage ----

		private static readonly Vector3 Avance = new(0f, -0.34f, 0.94f), Debout = new(0f, 0.94f, 0.34f);

		// Le bras gauche levé devant soi, la paume à hauteur de poitrine.
		public static Matrix Bras(Vector3 epaule, Matrix buste, float temps) =>
			Matrix.CreateTranslation(-epaule) * Matrix.CreateRotationX(-1.02f + 0.03f * MathF.Sin(temps * 1.9f)) * Matrix.CreateRotationZ(-0.1f) * Matrix.CreateTranslation(epaule) * buste;

		private static readonly Vector3[] Coins = new Vector3[3];
		public static void Tenir(EntityRenderer r, PlayerBody.Pose p, int objet, Matrix bras, Vector3 epaule, Vector3 oeil)
		{
			if (p.RideCard || p.LiesToward != Vector3.Zero) return;
			Main.instance.LoadItem(objet);
			if (TextureAssets.Item[objet] is not { IsLoaded: true } image) return;
			Rectangle f = Main.itemAnimations[objet]?.GetFrame(image.Value) ?? image.Value.Bounds;
			var av = new Vector3(p.Facing.X, 0f, p.Facing.Z);
			av = av.LengthSquared() > 1e-8f ? Vector3.Normalize(av) : Vector3.UnitZ;
			Vector3 co = Vector3.Cross(Vector3.Up, av);
			Matrix place = Matrix.CreateScale(-0.0625f, 0.0625f, 0.0625f) * new Matrix(co.X, co.Y, co.Z, 0f, 0f, 1f, 0f, 0f, av.X, av.Y, av.Z, 0f, 0f, 0f, 0f, 1f) * Matrix.CreateTranslation(p.Feet - oeil);
			Calculer(Vector3.Transform(new Vector3(epaule.X, epaule.Y - 12.3f, epaule.Z), bras), f.Width, f.Height, Coins);
			var l = (List<ItemInHand>)_mains?.GetValue(r);
			if (l == null) return;
			l.Add(new ItemInHand { Type = objet, Wide = f.Width, Tall = f.Height, LowerLeft = Vector3.Transform(Coins[0], place), UpperLeft = Vector3.Transform(Coins[1], place), LowerRight = Vector3.Transform(Coins[2], place), Light = Vector3.One });
		}
		private static FieldInfo _mains;

		// La torche est serrée un peu au-dessus de son pied. Coin en bas à gauche, en haut à gauche, en bas à droite.
		internal static void Calculer(Vector3 main, int l, int h, Vector3[] c)
		{
			const float e = 1.25f;
			c[0] = main - Avance * (l * 0.5f * e) - Debout * (h * 0.12f * e);
			c[1] = c[0] + Debout * (h * e);
			c[2] = c[0] + Avance * (l * e);
		}
	}
}
