using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;

namespace FouevilleLauncher
{
	// La vidéo du serveur, montrée la première fois qu'on clique sur Jouer. C'est Windows qui la lit (MFPlay) : rien à installer en plus.
	// Si Windows ne sait pas la lire, elle se ferme toute seule et le jeu démarre normalement.
	public class Trailer : NativeControlHost
	{
		[ComImport, Guid("a714590a-58af-430a-85bf-44f5ec838d85"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
		private interface ILecteur
		{
			[PreserveSig] int Play(); [PreserveSig] int Pause(); [PreserveSig] int Stop(); [PreserveSig] int FrameStep();
			[PreserveSig] int SetPosition(IntPtr a, IntPtr b); [PreserveSig] int GetPosition(IntPtr a, IntPtr b); [PreserveSig] int GetDuration(IntPtr a, IntPtr b);
			[PreserveSig] int SetRate(float v); [PreserveSig] int GetRate(IntPtr v); [PreserveSig] int GetSupportedRates(int a, IntPtr b, IntPtr c); [PreserveSig] int GetState(out int e);
			[PreserveSig] int CreateMediaItemFromURL(IntPtr a, int b, IntPtr c, IntPtr d); [PreserveSig] int CreateMediaItemFromObject(IntPtr a, int b, IntPtr c, IntPtr d);
			[PreserveSig] int SetMediaItem(IntPtr a); [PreserveSig] int ClearMediaItem(); [PreserveSig] int GetMediaItem(IntPtr a);
			[PreserveSig] int GetVolume(IntPtr v); [PreserveSig] int SetVolume(float v); [PreserveSig] int GetBalance(IntPtr v); [PreserveSig] int SetBalance(float v); [PreserveSig] int GetMute(IntPtr v); [PreserveSig] int SetMute(int v);
			[PreserveSig] int GetNativeVideoSize(IntPtr a, IntPtr b); [PreserveSig] int GetIdealVideoSize(IntPtr a, IntPtr b); [PreserveSig] int SetVideoSourceRect(IntPtr a); [PreserveSig] int GetVideoSourceRect(IntPtr a);
			[PreserveSig] int SetAspectRatioMode(int m); [PreserveSig] int GetAspectRatioMode(IntPtr m); [PreserveSig] int GetVideoWindow(IntPtr h); [PreserveSig] int UpdateVideo();
			[PreserveSig] int SetBorderColor(uint c); [PreserveSig] int GetBorderColor(IntPtr c); [PreserveSig] int InsertEffect(IntPtr a, int b); [PreserveSig] int RemoveEffect(IntPtr a); [PreserveSig] int RemoveAllEffects(); [PreserveSig] int Shutdown();
		}
		[StructLayout(LayoutKind.Sequential)] private struct Evenement { public int Genre, Code; public IntPtr Lecteur; public int Etat; public IntPtr Infos; }
		[ComImport, Guid("766c8ffb-5fdb-4fea-a28d-b912996f51bd"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
		private interface IRappel { [PreserveSig] void OnMediaPlayerEvent(IntPtr e); }
		[ComVisible(true), ClassInterface(ClassInterfaceType.None)]
		private class Rappel : IRappel
		{
			public Action<int, int> Quoi;
			public void OnMediaPlayerEvent(IntPtr p) { if (p == IntPtr.Zero) return; var e = Marshal.PtrToStructure<Evenement>(p); Quoi?.Invoke(e.Genre, e.Code); }
		}
		[DllImport("mfplay.dll", CharSet = CharSet.Unicode)] private static extern int MFPCreateMediaPlayer(string url, int jouer, uint options, IRappel rappel, IntPtr fenetre, out ILecteur lecteur);

		private readonly string _fichier;
		private ILecteur _l;
		private Rappel _r;
		private DispatcherTimer _h;
		private DateTime _debut;
		private bool _fini, _vue;
		public event Action Finie; // à la fin, ou si la lecture est impossible
		public event Action Vue;   // les images défilent

		public Trailer(string fichier) { _fichier = fichier; Focusable = false; }

		protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
		{
			IPlatformHandle h = base.CreateNativeControlCore(parent);
			Dispatcher.UIThread.Post(() => Ouvrir(h.Handle));
			return h;
		}

		private void Ouvrir(IntPtr fenetre)
		{
			if (_fini) return;
			try
			{
				_r = new Rappel { Quoi = (g, c) => Dispatcher.UIThread.Post(() => Recu(g, c)) };
				int r = MFPCreateMediaPlayer(_fichier, 1, 0, _r, fenetre, out _l);
				Noyau.Noter("trailer : ouvert, code 0x" + r.ToString("X8"));
				if (r < 0 || _l == null) { Arreter(); return; }
				_l.SetVolume(.85f);
				_l.SetBorderColor(0x170E0B);
			}
			catch (Exception e) { Noyau.Noter("trailer : " + e.Message); Arreter(); return; }
			_debut = DateTime.UtcNow;
			_h = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) =>
			{
				if (_l == null) return;
				_l.UpdateVideo(); // l'image suit la taille de la fenêtre
				if (!_vue && (DateTime.UtcNow - _debut).TotalSeconds > 10) { Noyau.Noter("trailer : rien au bout de 10 s"); Arreter(); }
				if ((DateTime.UtcNow - _debut).TotalSeconds > 90) Arreter();
			});
			_h.Start();
		}

		private void Recu(int genre, int code)
		{
			if (_fini) return;
			if (genre is 0 or 10 or 11 || code < 0) Noyau.Noter($"trailer : évènement {genre}, code 0x{code:X8}");
			if (code < 0 || genre is 10 or 11) { Arreter(); return; }
			if (genre == 0 && !_vue) { _vue = true; Vue?.Invoke(); }
		}

		public void Arreter()
		{
			if (_fini) return;
			_fini = true;
			Fermer();
			Finie?.Invoke();
		}

		private void Fermer()
		{
			_h?.Stop();
			if (_r != null) _r.Quoi = null;
			ILecteur l = _l;
			_l = null;
			if (l == null) return;
			try { l.Stop(); l.Shutdown(); Marshal.FinalReleaseComObject(l); } catch (Exception) { }
		}

		protected override void DestroyNativeControlCore(IPlatformHandle c) { _fini = true; Fermer(); base.DestroyNativeControlCore(c); }
	}
}
