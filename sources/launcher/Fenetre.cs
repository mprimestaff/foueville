using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using AvPath = Avalonia.Controls.Shapes.Path;

namespace FouevilleLauncher
{
	public class Fenetre : Window
	{
		// Les couleurs de MiniCorp : nuit, cyan, rose, blanc. Tout est carré, comme les mini blocs.
		private static IBrush C(string h) => new SolidColorBrush(Color.Parse(h));
		private static readonly IBrush Nuit = C("#0B0E17"), Panneau = C("#222A3D"), Creux = C("#141A28"), Clair = C("#37D5FC"), Rose = C("#E254FB"), Rouge = C("#A8383E"), Texte = C("#E6EAF2"), Pale = C("#A9B4CB");
		private static readonly CornerRadius Coin = new(2);
		private static readonly FontFamily Titres = new("avares://MiniCorpLauncher/res#Foupix600"), Corps = new("avares://MiniCorpLauncher/res#Founun400"), Gras = new("avares://MiniCorpLauncher/res#Founun700");

		public readonly Noyau N;
		private readonly Panel _page = new();
		private readonly StackPanel _menu = new() { Spacing = 6 };
		private readonly TextBlock _etat = T("", 14, Pale);
		private string _ou = "Jouer";
		private readonly Panel _tout = new();
		private Intro _intro;
		private TextBlock _version;
		private readonly StackPanel _maj = new() { Spacing = 8, Margin = new Thickness(6, 0, 0, 18), IsVisible = false };
		private readonly TextBlock _majTexte = T("", 13, Texte);
		private readonly BarreBlocs _majBarre = new(.53) { HorizontalAlignment = HorizontalAlignment.Left };
		private bool _aJoue, _seMetAJour;
		private Trailer _trailer;
		private Panel _ecran;
		private TextBlock _trailerTexte;
		private bool _occupe, _charge;
		private string _defaut = "";
		private bool? _serveurVu;
		private Process _serveur;

		public Fenetre() : this(new Noyau()) { }

		public Fenetre(Noyau n)
		{
			N = n;
			Title = "MiniCorp Launcher";
			(Width, Height, MinWidth, MinHeight) = (1080, 660, 900, 580);
			WindowStartupLocation = WindowStartupLocation.CenterScreen;
			Background = Nuit;
			FontFamily = Corps;
			Foreground = Texte;
			var gauche = new DockPanel { Width = 210, Margin = new Thickness(18, 22, 18, 18) };
			var logo = new Image { Source = new Bitmap(new MemoryStream(Noyau.Ressource("logo.png"))), Width = 200, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 24) };
			RenderOptions.SetBitmapInterpolationMode(logo, BitmapInterpolationMode.HighQuality);
			Icon = new WindowIcon(new MemoryStream(Noyau.Ressource("icone.png")));
			DockPanel.SetDock(logo, Dock.Top);
			var version = T("", 12, Pale);
			version.Text = "Version " + N.Liste.version;
			_version = version;
			var marque = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(6, 0, 0, 0) };
			var chapeau = new LogoMini { Width = 38, Height = 25, VerticalAlignment = VerticalAlignment.Center };
			var noms = new StackPanel();
			noms.Children.Add(new TextBlock { FontFamily = Gras, FontSize = 15, Inlines = new Avalonia.Controls.Documents.InlineCollection { new Avalonia.Controls.Documents.Run("Mini") { Foreground = Texte }, new Avalonia.Controls.Documents.Run("Corp") { Foreground = Clair }, new Avalonia.Controls.Documents.Run(" Launcher") { Foreground = Texte } } });
			noms.Children.Add(version);
			marque.Children.Add(chapeau);
			marque.Children.Add(noms);
			DockPanel.SetDock(marque, Dock.Bottom);
			gauche.Children.Add(logo);
			gauche.Children.Add(marque);
			_maj.Children.Add(_majTexte);
			_maj.Children.Add(_majBarre);
			DockPanel.SetDock(_maj, Dock.Bottom);
			gauche.Children.Add(_maj);
			gauche.Children.Add(_menu);
			var tout = new DockPanel();
			DockPanel.SetDock(gauche, Dock.Left);
			tout.Children.Add(gauche);
			tout.Children.Add(_page);
			_tout.Children.Add(tout);
			Content = _tout;
			DragDrop.SetAllowDrop(this, true);
			AddHandler(DragDrop.DropEvent, (_, e) => { if (e.Data.GetFiles()?.FirstOrDefault()?.TryGetLocalPath() is { } f) Deposer(f); });
			Aller("Jouer");
			Opened += async (_, _) => { if (N.Options.intro && !Environment.GetCommandLineArgs().Contains("--maj")) JouerIntro(); _ = Noyau.Balayer(Environment.ProcessPath); try { await Actualiser(); } finally { _charge = true; } if (!N.Options.trailerVu) _ = N.ChercherTrailer(); await MajLauncher(); };
			AddHandler(KeyDownEvent, (_, e) => { if (_intro != null) { e.Handled = true; _intro.Fermer(true); } else if (_trailer != null) { e.Handled = true; if (e.Key == Key.Escape) _trailer.Arreter(); } }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
			Closing += (_, e) =>
			{
				if (_serveur is { HasExited: false }) { e.Cancel = true; Aller("Héberger"); Dire("Arrête d'abord le serveur, sinon le monde ne sera pas enregistré."); }
			};
		}

		// Un clic ou une touche passe l'intro.
		private void JouerIntro()
		{
			if (_intro != null) return;
			_intro = new Intro(() => _charge, N.Options.sonIntro);
			_intro.PointerPressed += (_, e) => { e.Handled = true; _intro?.Fermer(true); };
			_intro.Finie += () => { _tout.Children.Remove(_intro); _intro = null; };
			_tout.Children.Add(_intro);
		}

		// Le trailer prend toute la fenêtre. Dessous, une ligne dit où en est la préparation du jeu, et un bouton le passe.
		private Task JouerTrailer()
		{
			var fin = new TaskCompletionSource();
			_trailer = new Trailer(N.FichierTrailer);
			_trailerTexte = T(_etat.Text, 14, Pale);
			_trailerTexte.Margin = new Thickness(20, 0, 20, 0);
			var bas = new DockPanel { Height = 54, Background = Nuit };
			Button passer = Petit("Passer", Panneau, () => _trailer?.Arreter());
			passer.Margin = new Thickness(0, 0, 16, 0);
			passer.VerticalAlignment = VerticalAlignment.Center;
			passer.Focusable = false;
			DockPanel.SetDock(passer, Dock.Right);
			bas.Children.Add(passer);
			bas.Children.Add(_trailerTexte);
			var g = new DockPanel { Background = Nuit };
			DockPanel.SetDock(bas, Dock.Bottom);
			g.Children.Add(bas);
			g.Children.Add(_trailer);
			_ecran = new Panel { Background = Nuit };
			_ecran.Children.Add(g);
			_trailer.Vue += () => { if (!N.Options.trailerVu) { N.Options.trailerVu = true; N.Garder(); } };
			_trailer.Finie += () => { _tout.Children.Remove(_ecran); (_trailer, _ecran, _trailerTexte) = (null, null, null); fin.TrySetResult(); };
			try { _tout.Children.Add(_ecran); }
			catch (Exception e) // pas de vidéo possible ici : on joue quand même
			{
				Noyau.Noter("trailer : " + e);
				try { _tout.Children.Remove(_ecran); } catch (Exception) { }
				(_trailer, _ecran, _trailerTexte) = (null, null, null);
				fin.TrySetResult();
			}
			return fin.Task;
		}

		private async void RevoirTrailer()
		{
			if (_trailer != null || _occupe) return;
			if (!N.TrailerPret) { Dire("Téléchargement du trailer..."); await N.ChercherTrailer(); }
			if (_trailer != null || _occupe) return;
			if (!N.TrailerPret) { Dire("Le trailer n'est pas disponible pour l'instant."); return; }
			_etat.Text = "";
			await JouerTrailer();
		}

		// Le launcher se remplace tout seul. Il ne redémarre que si le joueur n'est pas en train de s'en servir pour jouer.
		private async Task MajLauncher()
		{
			if (N.LauncherAJour || !OperatingSystem.IsWindows()) return;
			_maj.IsVisible = true;
			_seMetAJour = true;
			Avancer(0);
			try
			{
				string exe = Environment.ProcessPath;
				if (!await N.MajLauncher(exe, p => Dispatcher.UIThread.Post(() => Avancer(p)))) { _maj.IsVisible = false; return; }
				_majBarre.Part = 1;
				if (_occupe || _aJoue || _serveur is { HasExited: false }) { _majTexte.Text = "Mise à jour prête pour le prochain lancement."; return; }
				_majTexte.Text = "Mise à jour prête, le launcher redémarre...";
				while (_intro != null) await Task.Delay(100);
				await Task.Delay(900);
				if (_occupe || _aJoue || _serveur is { HasExited: false }) { _majTexte.Text = "Mise à jour prête pour le prochain lancement."; return; }
				Process.Start(new ProcessStartInfo(exe, "--maj") { UseShellExecute = false });
				Close();
			}
			catch (UnauthorizedAccessException e) { Noyau.Noter("maj : " + e.Message); _majBarre.IsVisible = false; _majTexte.Text = "Mise à jour impossible dans ce dossier. Déplace MiniCorpLauncher.exe sur le bureau."; }
			catch (Exception e) { Noyau.Noter("maj : " + e); _majBarre.IsVisible = false; _majTexte.Text = e is InvalidDataException or IOException ? e.Message : "Mise à jour remise à la prochaine ouverture."; }
			finally { _seMetAJour = false; }
		}

		private void Avancer(int p) { _majTexte.Text = $"Mise à jour du launcher : {p} %"; _majBarre.Part = p / 100f; }

		private async Task Actualiser()
		{
			try { await N.Chercher(); }
			catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException) { Dire("Pas de connexion : dernière liste connue utilisée."); }
			catch (Exception e) { Dire(e.Message); }
			if (N.Liste.serveur.adresse != "")
				_serveurVu = await Noyau.Repond(N.Liste.serveur.adresse, N.Liste.serveur.port);
			_version.Text = "Version " + N.Liste.version;
			Aller(_ou);
		}

		private void Dire(string t) => Dispatcher.UIThread.Post(() => { _etat.Text = t; if (_trailerTexte != null) _trailerTexte.Text = t; });

		public void Aller(string ou)
		{
			_ou = ou;
			if (_etat.Text == _defaut) _etat.Text = "";
			_etat.HorizontalAlignment = HorizontalAlignment.Left;
			_menu.Children.Clear();
			foreach (string p in new[] { "Jouer", "Mods", "Héberger", "Réglages" })
			{
				bool ici = p == ou;
				var b = new Button { Content = new TextBlock { Text = p, FontFamily = Gras, FontSize = 17 }, HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(14, 9), CornerRadius = Coin, Background = ici ? Panneau : Brushes.Transparent, Foreground = ici ? Clair : Texte, BorderThickness = new Thickness(0) };
				var rang = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
				rang.Children.Add(new Border { Width = 9, Height = 9, Background = ici ? Rose : Panneau, VerticalAlignment = VerticalAlignment.Center });
				rang.Children.Add(new TextBlock { Text = p, FontFamily = Gras, FontSize = 17 });
				b.Content = rang;
				b.Click += (_, _) => { _etat.Text = ""; Aller(p); };
				_menu.Children.Add(b);
			}
			(_etat.Parent as Panel)?.Children.Remove(_etat);
			_page.Children.Clear();
			_page.Children.Add(ou switch { "Mods" => PageMods(), "Héberger" => PageServeur(), "Réglages" => PageReglages(), _ => PageJouer() });
		}

		// ---- Pages ----

		private Control PageJouer()
		{
			var g = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
			var haut = new Panel { ClipToBounds = true };
			haut.Children.Add(new Image { Source = new Bitmap(new MemoryStream(Noyau.Ressource("heros.png"))), Stretch = Stretch.UniformToFill });
			haut.Children.Add(new Border { VerticalAlignment = VerticalAlignment.Bottom, Height = 200, Background = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative), GradientStops = { new GradientStop(Color.Parse("#000B0E17"), 0), new GradientStop(Color.Parse("#F00B0E17"), 1) } } });
			var boutons = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 12, Margin = new Thickness(0, 0, 0, 22) };
			_etat.HorizontalAlignment = HorizontalAlignment.Center;
			var ligne = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, HorizontalAlignment = HorizontalAlignment.Center };
			ModInfo manque = N.Manquants.FirstOrDefault();
			bool message = _etat.Text != "";
			if (N.Jeu == null)
			{
				_etat.Text = _etat.Text == "" ? "tModLoader n'est pas installé. Il est gratuit sur Steam si tu as Terraria." : _etat.Text;
				ligne.Children.Add(Gros("Installer tModLoader", Clair, () => Ouvrir("steam://install/1281930")));
				ligne.Children.Add(Gros("Revérifier", Panneau, () => { N.Jeu = N.TrouverJeu(); _etat.Text = ""; Aller("Jouer"); }));
			}
			else if (manque != null)
			{
				_etat.Text = _etat.Text == "" ? $"Il manque {manque.titre}. Ajoute-le une fois, et c'est bon." : _etat.Text;
				ligne.Children.Add(Gros("Ajouter " + manque.titre, Clair, () => Aller("Mods")));
			}
			else
			{
				bool serveur = N.Liste.serveur.adresse != "";
				if (serveur) ligne.Children.Add(Gros("Rejoindre le serveur", Clair, () => Lancer(true), !_occupe));
				ligne.Children.Add(Gros(serveur ? "Jouer seul" : "Jouer", serveur ? Panneau : Clair, () => Lancer(false), !_occupe));
				if (_etat.Text == "") _etat.Text = !serveur ? "Le serveur n'est pas encore ouvert. Tu peux jouer seul ou héberger." : _serveurVu == null ? "Recherche du serveur..." : _serveurVu.Value ? "Le serveur est ouvert." : "Le serveur ne répond pas pour l'instant.";
			}
			_defaut = message ? "" : _etat.Text;
			if (N.Jeu != null && manque == null)
			{
				if (N.Options.pseudo == "") N.Options.pseudo = Noyau.PseudoValide(N.DernierPerso());
				var pseudo = new TextBox { Text = N.Options.pseudo, Watermark = "Ton pseudo", MaxLength = 20, Width = 260, FontFamily = Gras, FontSize = 18, Foreground = Texte, Background = Nuit, BorderBrush = Clair, BorderThickness = new Thickness(2), CornerRadius = Coin, Padding = new Thickness(12, 9), HorizontalContentAlignment = HorizontalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
				pseudo.TextChanged += (_, _) => N.Options.pseudo = Noyau.PseudoValide(pseudo.Text);
				var rang = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center };
				var tete = new Border { Width = 46, Height = 46, Background = Nuit, BorderBrush = Clair, BorderThickness = new Thickness(2), CornerRadius = Coin, Child = Tete() };
				ToolTip.SetTip(tete, "Glisse ton skin Minecraft (.png) sur cette fenêtre");
				pseudo.TextChanged += (_, _) => tete.Child = Tete();
				rang.Children.Add(tete);
				rang.Children.Add(pseudo);
				boutons.Children.Add(rang);
				var aide = T("Glisse ton skin Minecraft sur la fenêtre pour le porter.", 13, Pale);
				aide.HorizontalAlignment = HorizontalAlignment.Center;
				boutons.Children.Add(new Border { Child = aide, Background = new SolidColorBrush(Color.Parse("#C00B0E17")), CornerRadius = Coin, Padding = new Thickness(10, 4), HorizontalAlignment = HorizontalAlignment.Center });
			}
			boutons.Children.Add(ligne);
			if (_occupe) boutons.Children.Add(new BarreBlocs { HorizontalAlignment = HorizontalAlignment.Center });
			boutons.Children.Add(_etat);
			haut.Children.Add(boutons);
			g.Children.Add(haut);
			var bas = new Grid { ColumnDefinitions = new ColumnDefinitions(string.Join(",", N.Liste.nouvelles.Take(3).Select(_ => "*"))), Margin = new Thickness(18, 16, 18, 18), Height = 132 };
			int i = 0;
			foreach (Nouvelle a in N.Liste.nouvelles.Take(3))
			{
				var s = new StackPanel { Spacing = 5 };
				s.Children.Add(new TextBlock { Text = a.titre, FontFamily = Gras, FontSize = 17, Foreground = Clair });
				s.Children.Add(T(a.texte, 14, Pale));
				var b = new Border { Child = s, Margin = new Thickness(6, 0) };
				Grid.SetColumn(b, i++);
				bas.Children.Add(b);
			}
			Grid.SetRow(bas, 1);
			g.Children.Add(bas);
			return g;
		}

		private Control PageMods()
		{
			var s = Page("Mods", "Foueville garde ses mods à part. Ton Terraria normal n'est pas modifié.");
			foreach (ModInfo m in N.Liste.mods)
			{
				Noyau.Etat e = N.EtatDe(m);
				var d = new DockPanel();
				var droite = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
				DockPanel.SetDock(droite, Dock.Right);
				if (!m.requis && e != Noyau.Etat.Manque)
				{
					var c = new ToggleSwitch { IsChecked = N.Actif(m), OnContent = "Activé", OffContent = "Coupé", FontFamily = Corps };
					c.IsCheckedChanged += (_, _) => { if (c.IsChecked == true) N.Options.coupes.Remove(m.nom); else if (!N.Options.coupes.Contains(m.nom)) N.Options.coupes.Add(m.nom); N.Garder(); };
					droite.Children.Add(c);
				}
				else if (e == Noyau.Etat.Manque && m.joueur)
				{
					droite.Children.Add(Petit("Voir sur Steam", Panneau, () => Ouvrir("steam://url/CommunityFilePage/" + m.atelier)));
					droite.Children.Add(T(m.requis ? "Obligatoire" : "Facultatif", 14, m.requis ? C("#FF9A90") : Pale));
				}
				else droite.Children.Add(T(e == Noyau.Etat.Pret ? "Prêt" : m.joueur ? "Mise à jour" : "S'installe au lancement", 14, C("#37D5FC")));
				d.Children.Add(droite);
				var t = new StackPanel { Spacing = 1 };
				t.Children.Add(new TextBlock { Text = m.titre, FontFamily = Gras, FontSize = 16 });
				t.Children.Add(T(m.texte, 14, Pale));
				d.Children.Add(t);
				s.Children.Add(new Border { Background = Creux, CornerRadius = Coin, Padding = new Thickness(16, 11), MinHeight = 62, Child = d });
			}
			var zone = new Grid { MinHeight = 104, Margin = new Thickness(0, 8, 0, 0) };
			zone.Children.Add(new Rectangle { Stroke = Rose, StrokeThickness = 2, StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 5, 4 }, Fill = C("#1AE254FB"), RadiusX = 2, RadiusY = 2 });
			var z = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 8 };
			z.Children.Add(new TextBlock { Text = "Dépose ici un fichier .tmod", FontFamily = Gras, FontSize = 18, Foreground = Rose, HorizontalAlignment = HorizontalAlignment.Center });
			var choix = Petit("Choisir un fichier", Panneau, Choisir);
			choix.HorizontalAlignment = HorizontalAlignment.Center;
			z.Children.Add(choix);
			zone.Children.Add(z);
			s.Children.Add(zone);
			s.Children.Add(_etat);
			return new ScrollViewer { Content = s };
		}

		private Control PageServeur()
		{
			var s = Page("Héberger", "Ouvre un de tes mondes à d'autres joueurs, depuis ce PC. Fais-en d'abord un en jouant seul.");
			var mondes = N.Mondes();
			bool tourne = _serveur is { HasExited: false };
			if (N.Jeu == null || mondes.Count == 0)
			{
				s.Children.Add(T(N.Jeu == null ? "tModLoader n'est pas installé." : "Aucun monde pour l'instant.", 16, Texte));
				return s;
			}
			var liste = new ComboBox { ItemsSource = mondes.Select(m => System.IO.Path.GetFileNameWithoutExtension(m)).ToList(), SelectedIndex = 0, Width = 300, IsEnabled = !tourne };
			var port = new NumericUpDown { Value = 7777, Minimum = 1024, Maximum = 65535, Increment = 1, FormatString = "0", Width = 160, IsEnabled = !tourne };
			var joueurs = new NumericUpDown { Value = 8, Minimum = 1, Maximum = 32, Increment = 1, FormatString = "0", Width = 160, IsEnabled = !tourne };
			s.Children.Add(Champ("Monde", liste));
			s.Children.Add(Champ("Port", port));
			s.Children.Add(Champ("Joueurs au maximum", joueurs));
			var l = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 10, 0, 0) };
			if (!tourne)
				l.Children.Add(Gros("Démarrer", Clair, async () =>
				{
					try
					{
						await N.Preparer(Dire);
						if (await Noyau.Repond("127.0.0.1", (int)port.Value)) { Dire("Ce port est déjà pris par un autre programme."); return; }
						_serveur = Process.Start(N.CommandeServeur(mondes[liste.SelectedIndex], (int)port.Value, (int)joueurs.Value));
						_serveur.EnableRaisingEvents = true;
						_serveur.Exited += (_, _) => Dispatcher.UIThread.Post(() => { _etat.Text = "Serveur arrêté."; if (_ou == "Héberger") Aller(_ou); });
						_etat.Text = "Le serveur démarre. Compte une trentaine de secondes, puis rejoins 127.0.0.1 depuis ce PC.";
						Aller("Héberger");
					}
					catch (Exception e) { Dire(e.Message); }
				}));
			else
			{
				l.Children.Add(Gros("Enregistrer", Panneau, () => { N.Ordonner("sauvegarder"); Dire("Monde enregistré."); }));
				l.Children.Add(Gros("Arrêter", Rouge, () => { N.Ordonner("quitter"); Dire("Le serveur enregistre le monde et se ferme..."); }));
			}
			s.Children.Add(l);
			s.Children.Add(_etat);
			s.Children.Add(T("Ne joue pas seul sur ce monde pendant que le serveur tourne. Pour des amis hors de chez toi, il faut ouvrir le port sur ta box.", 14, Pale));
			return s;
		}

		private Control PageReglages()
		{
			var s = Page("Réglages", "Les touches et options du jeu se changent dans le jeu. Ici, c'est pour le dépannage.");
			s.Children.Add(Champ("Dossier de tModLoader", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { Petit("Changer", Panneau, async () =>
			{
				var d = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Dossier de tModLoader" });
				if (d.FirstOrDefault()?.TryGetLocalPath() is not { } p) return;
				if (!Noyau.Bon(p)) { Dire("Ce dossier ne contient pas tModLoader."); return; }
				N.Options.tmodloader = N.Jeu = p;
				N.Garder();
				Aller("Réglages");
			}), T(N.Jeu ?? "Introuvable", 14, Pale) } }));
			s.Children.Add(Champ("Touches façon Minecraft", Petit("Remettre par défaut", Panneau, () => { N.RemettreTouches(); Dire("Touches remises. Relance le jeu pour les utiliser."); })));
			CheckBox Case(string nom, bool v, Action<bool> f) { var c = new CheckBox { Content = nom, IsChecked = v, FontFamily = Corps }; c.IsCheckedChanged += (_, _) => { f(c.IsChecked == true); N.Garder(); }; return c; }
			s.Children.Add(Champ("Intro MiniCorp", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18, Children = { Case("Au démarrage", N.Options.intro, v => N.Options.intro = v), Case("Avec le son", N.Options.sonIntro, v => N.Options.sonIntro = v), Petit("Revoir", Panneau, JouerIntro) } }));
			if (OperatingSystem.IsWindows()) s.Children.Add(Champ("Trailer de Foueville", Petit("Revoir", Panneau, RevoirTrailer)));
			s.Children.Add(Champ("Mondes et personnages", Petit("Ouvrir le dossier", Panneau, () => Ouvrir(N.Instance))));
			s.Children.Add(_etat);
			return s;
		}

		// ---- Actions ----

		private async void Lancer(bool serveur)
		{
			if (_occupe) return;
			if (_seMetAJour) { Dire("Le launcher se met à jour. Il redémarre dans un instant, puis tu pourras jouer."); return; }
			_occupe = true;
			try
			{
				if (N.Options.pseudo.Length < 2) { Dire("Choisis ton pseudo : au moins 2 lettres."); return; }
				N.Garder();
				Dire("Préparation des mods...");
				await Task.Yield();
				Aller("Jouer");
				// Le launcher a pu rester ouvert des heures : on relit la liste avant chaque partie.
				try { await N.Chercher(); } catch (Exception) { }
				// La première fois, le trailer passe pendant que les mods se préparent derrière.
				bool premiere = !N.Options.trailerVu && OperatingSystem.IsWindows();
				Task video = premiere ? N.ChercherTrailer() : Task.CompletedTask;
				Task mods = N.Preparer(Dire);
				if (premiere)
				{
					await Task.WhenAny(video, Task.WhenAll(mods, Task.Delay(20000)));
					if (N.TrailerPret && !mods.IsFaulted)
					{
						Task film = JouerTrailer();
						if (await Task.WhenAny(film, mods) == mods)
						{
							if (mods.IsFaulted) _trailer?.Arreter(); else Dire("Foueville est prêt. Le jeu démarre après la vidéo.");
							await film;
						}
					}
				}
				await mods;
				_aJoue = true;
				ProcessStartInfo c = N.Commande(serveur);
				N.Demander(serveur);
				Process.Start(c);
				Dire("Le jeu démarre. La première fois, ça peut prendre une minute.");
				await Task.Delay(9000);
				WindowState = WindowState.Minimized;
			}
			catch (Exception e) { Noyau.Noter("jouer : " + e); Dire(e.Message); }
			finally { _occupe = false; if (_ou == "Jouer") Aller("Jouer"); }
		}

		private async void Choisir()
		{
			var f = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Choisir un mod", FileTypeFilter = new[] { new FilePickerFileType("Mod tModLoader") { Patterns = new[] { "*.tmod" } } } });
			if (f.FirstOrDefault()?.TryGetLocalPath() is { } p) Deposer(p);
		}

		// La tête du skin, avec sa seconde couche.
		private Control Tete()
		{
			try
			{
				if (N.Options.pseudo.Length < 2 || !File.Exists(N.FichierSkin)) return new TextBlock { Text = "+", FontFamily = Titres, FontSize = 26, Foreground = Clair, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
				var b = new Bitmap(new MemoryStream(File.ReadAllBytes(N.FichierSkin)));
				var p = new Panel();
				foreach (int x in new[] { 8, 40 })
				{
					var i = new Image { Source = new CroppedBitmap(b, new PixelRect(x, 8, 8, 8)), Stretch = Stretch.Fill };
					RenderOptions.SetBitmapInterpolationMode(i, BitmapInterpolationMode.None);
					p.Children.Add(i);
				}
				return p;
			}
			catch (Exception) { return null; }
		}

		public void Deposer(string f)
		{
			if (f.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
			{
				try { N.PoserSkin(f); N.Garder(); Aller("Jouer"); _etat.Text = "Ton skin est mis. Tu l'auras en entrant dans le jeu."; }
				catch (Exception e) { _etat.Text = e is InvalidDataException ? e.Message : "Impossible de lire cette image."; }
				return;
			}
			try { ModInfo m = N.Deposer(f); _etat.Text = m.titre + " est ajouté."; }
			catch (Exception e) { _etat.Text = e is InvalidDataException ? e.Message : "Impossible de lire ce fichier."; }
			Aller("Mods");
		}

		private void Ouvrir(string quoi)
		{
			try { Process.Start(new ProcessStartInfo(quoi) { UseShellExecute = true }); }
			catch (Exception) { Dire("Impossible d'ouvrir : Steam est-il installé ?"); }
		}

		// ---- Petites pièces ----

		private static TextBlock T(string t, double k, IBrush c) => new() { Text = t, FontSize = k, Foreground = c, FontFamily = Corps, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
		private static TextBlock Titre(string t, double k) => new() { Text = t, FontSize = k, Foreground = Clair, FontFamily = Titres };

		private static StackPanel Page(string titre, string texte)
		{
			var s = new StackPanel { Spacing = 10, Margin = new Thickness(12, 24, 34, 24) };
			s.Children.Add(Titre(titre, 32));
			TextBlock t = T(texte, 15, Pale);
			t.Margin = new Thickness(0, 0, 0, 10);
			s.Children.Add(t);
			return s;
		}

		private static Control Champ(string nom, Control c)
		{
			var g = new Grid { ColumnDefinitions = new ColumnDefinitions("230,*"), MinHeight = 44 };
			g.Children.Add(new TextBlock { Text = nom, FontFamily = Gras, FontSize = 15, VerticalAlignment = VerticalAlignment.Center });
			Grid.SetColumn(c, 1);
			c.HorizontalAlignment = HorizontalAlignment.Left;
			g.Children.Add(c);
			return g;
		}

		private static Button Bouton(string t, IBrush fond, double k, Thickness p, Action a, bool actif)
		{
			var b = new Button { Content = new TextBlock { Text = t, FontFamily = Gras, FontSize = k }, Background = fond, Foreground = fond == Clair ? Nuit : Texte, Padding = p, CornerRadius = Coin, BorderThickness = new Thickness(0), IsEnabled = actif, HorizontalContentAlignment = HorizontalAlignment.Center };
			b.Click += (_, _) => a();
			return b;
		}
		private static Button Gros(string t, IBrush fond, Action a, bool actif = true) => Bouton(t, fond, 21, new Thickness(30, 11), a, actif);
		private static Button Petit(string t, IBrush fond, Action a) => Bouton(t, fond, 14, new Thickness(14, 6), a, true);
	}
}
