using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using PulsePad;

namespace PulsePad.UiProbe
{
    internal sealed class ProbeWindow : NativeWindow
    {
        public int Paints;
        public int EraseBg;
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x000F) Paints++;
            if (m.Msg == 0x0014) EraseBg++;
            base.WndProc(ref m);
        }
    }
    internal static class Program
    {
        private static T F<T>(object o, string n) { return (T)o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o); }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        private static IntPtr LP(int x, int y) { return (IntPtr)((y << 16) | (x & 65535)); }
        [STAThread]
        private static void Main()
        {
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "hover-probe");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Application.EnableVisualStyles();
            using (MainForm f = new MainForm(Path.Combine(dir, "appdata"), true, false, false))
            {
                f.StartPosition = FormStartPosition.Manual; f.Location = new Point(30, 30); f.Show();
                for (int i = 0; i < 15; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(30); }
                BufferedPanel body = F<BufferedPanel>(f.Mapping, "body");
                MethodInfo gs = typeof(Control).GetMethod("GetStyle", BindingFlags.Instance | BindingFlags.NonPublic);
                Console.WriteLine("body style=" + gs.Invoke(body, new object[] { ControlStyles.UserPaint }) + "," + gs.Invoke(body, new object[] { ControlStyles.AllPaintingInWmPaint }) + "," + gs.Invoke(body, new object[] { ControlStyles.OptimizedDoubleBuffer }) + "," + gs.Invoke(body, new object[] { ControlStyles.Opaque }) + " bounds=" + body.Bounds + " visible=" + body.Visible);
                ProbeWindow probe = new ProbeWindow(); probe.AssignHandle(body.Handle);
                Application.DoEvents();
                Console.WriteLine("after settle paints=" + probe.Paints + " erase=" + probe.EraseBg + " hover=[" + F<string>(f.Mapping, "hoverAction") + "] tip=[" + F<string>(f.Mapping, "lastTipText") + "]");
                probe.Paints = 0; probe.EraseBg = 0;
                for (int x = 160; x <= 600; x += 20)
                {
                    SendMessage(body.Handle, 0x200, IntPtr.Zero, LP(x, 105));
                    Application.DoEvents();
                    Console.WriteLine("move " + x + ",105 -> paints=" + probe.Paints + " erase=" + probe.EraseBg + " hover=[" + F<string>(f.Mapping, "hoverAction") + "] tip=[" + F<string>(f.Mapping, "lastTipText") + "]");
                }
                probe.Paints = 0;
                for (int i = 0; i < 12; i++)
                {
                    SendMessage(body.Handle, 0x200, IntPtr.Zero, LP(64 + i * 2, 18));
                    Application.DoEvents();
                    Console.WriteLine("tab " + (64 + i * 2) + ",18 -> paints=" + probe.Paints + " erase=" + probe.EraseBg + " hover=[" + F<string>(f.Mapping, "hoverAction") + "] tip=[" + F<string>(f.Mapping, "lastTipText") + "]");
                }
                f.Close();
            }
        }
    }
}
