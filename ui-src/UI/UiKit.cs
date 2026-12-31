using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MusicUnlock.UI
{
    public static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(244, 246, 248);
        public static readonly Color Card = Color.White;
        public static readonly Color Border = Color.FromArgb(226, 232, 240);
        public static readonly Color Text = Color.FromArgb(31, 41, 55);
        public static readonly Color Muted = Color.FromArgb(107, 114, 128);
        public static readonly Color Faint = Color.FromArgb(156, 163, 175);
        public static readonly Color Accent = Color.FromArgb(37, 99, 235);
        public static readonly Color AccentHover = Color.FromArgb(29, 78, 216);
        public static readonly Color AccentDown = Color.FromArgb(30, 64, 175);
        public static readonly Color Success = Color.FromArgb(5, 150, 105);
        public static readonly Color Danger = Color.FromArgb(220, 38, 38);
        public static readonly Color Warning = Color.FromArgb(217, 119, 6);
        public static readonly Font MonoFont = new Font("Consolas", 8.8f, FontStyle.Regular, GraphicsUnit.Point);

        /// <summary>系统 DPI / 96。界面尺寸统一按 96 DPI 设计，绘制控件时显式乘以此系数；字体以 pt 为单位随 DPI 自动放大。</summary>
        public static readonly float Scale = InitScale();

        private static float InitScale()
        {
            try
            {
                using (var g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    float s = g.DpiX / 96f;
                    if (s < 1f) s = 1f;
                    return s;
                }
            }
            catch { return 1f; }
        }

        public static int S(int px) { return (int)Math.Round(px * Scale); }
        public static float SF(float px) { return px * Scale; }
        public static Point Pt(int x, int y) { return new Point(S(x), S(y)); }
        public static Size Sz(int w, int h) { return new Size(S(w), S(h)); }
        public static Padding Pad(int left, int top, int right, int bottom) { return new Padding(S(left), S(top), S(right), S(bottom)); }

        public static Font UiFont(float pt, FontStyle style = FontStyle.Regular)
        {
            return new Font("Microsoft YaHei UI", pt, style, GraphicsUnit.Point);
        }

        public static GraphicsPath RoundRect(RectangleF rect, float radius)
        {
            var path = new GraphicsPath();
            float d = radius * 2f;
            if (d > rect.Width) d = rect.Width;
            if (d > rect.Height) d = rect.Height;
            if (d <= 0.1f)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static Button MakeButton(string text, int width, bool primary)
        {
            var b = new Button();
            b.Text = text;
            b.Width = S(width);
            b.Height = S(32);
            b.Font = UiFont(9f);
            b.FlatStyle = FlatStyle.Flat;
            b.UseVisualStyleBackColor = false;
            b.Cursor = Cursors.Hand;
            b.TabStop = true;
            b.FlatAppearance.BorderSize = 1;
            if (primary)
            {
                b.BackColor = Accent;
                b.ForeColor = Color.White;
                b.FlatAppearance.BorderColor = Accent;
                b.FlatAppearance.MouseOverBackColor = AccentHover;
                b.FlatAppearance.MouseDownBackColor = AccentDown;
            }
            else
            {
                b.BackColor = Color.White;
                b.ForeColor = Text;
                b.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(248, 250, 252);
                b.FlatAppearance.MouseDownBackColor = Color.FromArgb(241, 245, 249);
            }
            b.Paint += (s, e) =>
            {
                if (!b.Enabled)
                {
                    using (var bg = new SolidBrush(Color.FromArgb(241, 245, 249)))
                        e.Graphics.FillRectangle(bg, b.ClientRectangle);
                    using (var bd = new Pen(Color.FromArgb(226, 232, 240)))
                        e.Graphics.DrawRectangle(bd, 0, 0, b.Width - 1, b.Height - 1);
                    TextRenderer.DrawText(e.Graphics, b.Text, b.Font, b.ClientRectangle, Color.FromArgb(148, 163, 184),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
            };
            return b;
        }

        public static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            double kb = bytes / 1024.0;
            if (kb < 1024) return kb.ToString(kb < 10 ? "0.0" : "0") + " KB";
            double mb = kb / 1024.0;
            if (mb < 1024) return mb.ToString(mb < 10 ? "0.00" : "0.0") + " MB";
            return (mb / 1024.0).ToString("0.00") + " GB";
        }
    }

    public sealed class CardPanel : Panel
    {
        public Color BorderColor = Theme.Border;

        public CardPanel()
        {
            BackColor = Color.White;
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(BorderColor, 1f))
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    public sealed class SlimProgressBar : Control
    {
        private int _value1000;
        public Color AccentColor = Theme.Accent;
        public Color TrackColor = Color.FromArgb(229, 231, 235);

        public SlimProgressBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            Height = 8;
        }

        public int Value1000
        {
            get { return _value1000; }
            set
            {
                int v = Math.Max(0, Math.Min(1000, value));
                if (v == _value1000) return;
                _value1000 = v;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var track = new RectangleF(0, 0, Width, Height);
            using (var path = Theme.RoundRect(track, Height / 2f))
            using (var br = new SolidBrush(TrackColor))
                g.FillPath(br, path);
            if (_value1000 > 0)
            {
                float w = (float)(Width * _value1000 / 1000.0);
                if (w < 4) w = 4;
                var fill = new RectangleF(0, 0, Math.Min(Width, w), Height);
                using (var path = Theme.RoundRect(fill, Height / 2f))
                using (var br = new SolidBrush(AccentColor))
                    g.FillPath(br, path);
            }
        }
    }

    /// <summary>自绘卡片式列表，保持现代扁平观感。</summary>
    /// <summary>自绘标题栏面板：窗口缩放时整体重绘，避免右侧徽标留下旧位置的残影。</summary>
    public sealed class HeaderPanel : Panel
    {
        public HeaderPanel()
        {
            ResizeRedraw = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }
    }

    public sealed class FileListView : ListView
    {
        public Font HeaderFont = Theme.UiFont(8.6f, FontStyle.Bold);
        public Font BodyFont = Theme.UiFont(9.2f);
        public Font SmallFont = Theme.UiFont(8.6f);
        public event PaintEventHandler EmptyPaint;

        public FileListView()
        {
            OwnerDraw = true;
            View = View.Details;
            FullRowSelect = true;
            HideSelection = false;
            BorderStyle = BorderStyle.None;
            HeaderStyle = ColumnHeaderStyle.Nonclickable;
            MultiSelect = true;
            ShowItemToolTips = true;
            BackColor = Color.White;
            ForeColor = Theme.Text;
            Font = BodyFont;
            ResizeRedraw = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Items.Count == 0 && EmptyPaint != null)
                EmptyPaint(this, e);
        }
    }

    /// <summary>列表为空时的占位提示层（包含与列表一致的表头与三行居中提示）。</summary>
    public sealed class EmptyStatePanel : Panel
    {
        public FileListView List;
        public int HeaderHeight = 32;
        public bool IsDragOver;

        public EmptyStatePanel()
        {
            DoubleBuffered = true;
            BackColor = Color.White;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Color.White);
            int hh = Math.Max(Theme.S(20), HeaderHeight);
            using (var bg = new SolidBrush(Color.FromArgb(248, 250, 252)))
                g.FillRectangle(bg, 0, 0, Width, hh);
            using (var line = new Pen(Color.FromArgb(226, 232, 240)))
                g.DrawLine(line, 0, hh - 1, Width, hh - 1);
            if (List != null)
            {
                string[] headers = { "文件名", "格式", "大小", "状态", "输出 / 说明" };
                int x = 0;
                for (int i = 0; i < List.Columns.Count && i < headers.Length; i++)
                {
                    int w = List.Columns[i].Width;
                    var hr = new Rectangle(x + Theme.S(12), 0, Math.Max(Theme.S(10), w - Theme.S(16)), hh);
                    TextRenderer.DrawText(g, headers[i], List.HeaderFont, hr, Color.FromArgb(100, 116, 139),
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                    x += w;
                }
            }
            var area = new Rectangle(0, hh, Width, Height - hh);
            if (IsDragOver)
            {
                using (var bg = new SolidBrush(Color.FromArgb(239, 246, 255)))
                    g.FillRectangle(bg, area);
            }
            int cy = area.Y + Math.Max(Theme.S(56), area.Height / 2 - Theme.S(26));
            using (var f1 = Theme.UiFont(13f, FontStyle.Bold))
            using (var f2 = Theme.UiFont(9f))
            {
                var r1 = new Rectangle(Theme.S(10), cy - Theme.S(34), Width - Theme.S(20), Theme.S(32));
                TextRenderer.DrawText(g, IsDragOver ? "松开鼠标，添加到列表" : "把加密歌曲或文件夹拖到这里", f1, r1, Color.FromArgb(107, 114, 128),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                var r2 = new Rectangle(Theme.S(10), cy + Theme.S(4), Width - Theme.S(20), Theme.S(24));
                TextRenderer.DrawText(g, "支持 NCM / QMC / KGM / KGMA / KGG / KWM，或点击左上角“添加文件”", f2, r2, Theme.Faint,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                var r3 = new Rectangle(Theme.S(10), cy + Theme.S(30), Width - Theme.S(20), Theme.S(24));
                TextRenderer.DrawText(g, "全程本地离线处理 · 纯界面调度外部 Python 源码 · 原格式不重编码", f2, r3, Theme.Faint,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }
    }
}
