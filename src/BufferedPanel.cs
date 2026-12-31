using System.Windows.Forms;

namespace PulsePad
{
    /// <summary>
    /// Fully owner-painted double-buffered surface. A stock WinForms Panel is not double buffered
    /// and erases its background on every Invalidate, so moving the pointer across the mapping rows
    /// produced visible flicker. UserPaint + AllPaintingInWmPaint + OptimizedDoubleBuffer composes
    /// each hover frame off-screen and presents it in one blit.
    /// </summary>
    public sealed class BufferedPanel : Panel
    {
        public BufferedPanel()
        {
            SetStyle(ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.Opaque, true);
            UpdateStyles();
        }
    }
}
