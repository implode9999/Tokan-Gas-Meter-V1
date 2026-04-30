using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace TokenWatch
{
    public sealed class TokenWatchForm : Form
    {
        private readonly Timer refreshTimer;
        private readonly TokenLogReader reader;
        private const int DesignWidth = 860;
        private const int DesignHeight = 500;
        private const float DesignAspect = DesignWidth / (float)DesignHeight;
        private readonly Rectangle closeButton = new Rectangle(824, 18, 22, 22);
        private readonly Rectangle minimizeButton = new Rectangle(792, 18, 22, 22);
        private readonly string windowStatePath;
        private readonly Icon appIcon;
        private TokenSnapshot snapshot = TokenSnapshot.Empty;
        private string status = "Looking for Codex activity...";
        private bool showInfoOverlay;

        public TokenWatchForm()
        {
            Text = "Token Watch";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            MinimumSize = new Size(688, 400);
            ClientSize = new Size(DesignWidth, DesignHeight);
            BackColor = Color.FromArgb(18, 22, 27);
            Font = new Font("Segoe UI", 10f, FontStyle.Regular);
            appIcon = LoadAppIcon();
            Icon = appIcon;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;

            reader = new TokenLogReader();
            windowStatePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "window-state.txt");
            RestoreWindowPlacement();
            refreshTimer = new Timer { Interval = 30 * 1000 };
            refreshTimer.Tick += (sender, args) => RefreshData();
            refreshTimer.Start();

            var tray = new NotifyIcon
            {
                Icon = appIcon,
                Visible = true,
                Text = "Token Watch"
            };
            tray.DoubleClick += (sender, args) =>
            {
                Show();
                WindowState = FormWindowState.Normal;
                Activate();
            };
            tray.ContextMenuStrip = new ContextMenuStrip();
            tray.ContextMenuStrip.Items.Add("Show", null, (s, e) => { Show(); WindowState = FormWindowState.Normal; Activate(); });
            tray.ContextMenuStrip.Items.Add("Info", null, (s, e) => ToggleInfoOverlay());
            tray.ContextMenuStrip.Items.Add("Exit", null, (s, e) => { tray.Visible = false; Application.Exit(); });

            Resize += (sender, args) =>
            {
                if (WindowState == FormWindowState.Minimized)
                    Hide();
                else
                {
                    SaveWindowPlacement();
                    Invalidate();
                }
            };
            Move += (sender, args) => SaveWindowPlacement();

            RefreshData();
        }

        private void ToggleInfoOverlay()
        {
            showInfoOverlay = !showInfoOverlay;
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            Invalidate();
        }

        private static Icon LoadAppIcon()
        {
            try
            {
                var baseDir = AppDomain.CurrentDomain.BaseDirectory;
                var candidates = new[]
                {
                    Path.Combine(baseDir, "assets", "tokan-gas-meter.ico"),
                    Path.Combine(Directory.GetParent(baseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)).FullName, "assets", "tokan-gas-meter.ico")
                };
                foreach (var iconPath in candidates)
                    if (File.Exists(iconPath)) return new Icon(iconPath);
                return SystemIcons.Application;
            }
            catch
            {
                return SystemIcons.Application;
            }
        }

        private void RefreshData()
        {
            try
            {
                if (!IsCodexRunning())
                {
                    status = "Codex is not running; polling paused";
                    snapshot.PolledAt = DateTime.UtcNow;
                    Invalidate();
                    return;
                }

                snapshot = reader.ReadLatest();
                status = snapshot.Found ? "Live estimate from latest Codex session log" : "Waiting for a Codex token event";
            }
            catch (Exception ex)
            {
                status = "Could not read Codex logs: " + ex.Message;
                LogError(ex);
                snapshot = TokenSnapshot.Empty;
            }

            Invalidate();
        }

        private static void LogError(Exception ex)
        {
            try
            {
                var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "token-watch-error.log");
                File.AppendAllText(path, DateTime.Now.ToString("s", CultureInfo.InvariantCulture) + " " + ex + Environment.NewLine);
            }
            catch
            {
            }
        }

        private void RestoreWindowPlacement()
        {
            try
            {
                if (!File.Exists(windowStatePath))
                {
                    CenterToScreen();
                    return;
                }
                var parts = File.ReadAllText(windowStatePath).Split(',');
                if (parts.Length != 4)
                {
                    CenterToScreen();
                    return;
                }
                int x, y, w, h;
                if (!int.TryParse(parts[0], out x) || !int.TryParse(parts[1], out y) || !int.TryParse(parts[2], out w) || !int.TryParse(parts[3], out h))
                {
                    CenterToScreen();
                    return;
                }
                if (w < MinimumSize.Width || h < MinimumSize.Height)
                {
                    CenterToScreen();
                    return;
                }
                Location = new Point(x, y);
                ClientSize = new Size(w, h);
            }
            catch
            {
                CenterToScreen();
            }
        }

        private void SaveWindowPlacement()
        {
            if (WindowState != FormWindowState.Normal || windowStatePath == null) return;
            try
            {
                File.WriteAllText(windowStatePath, string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3}", Left, Top, ClientSize.Width, ClientSize.Height));
            }
            catch
            {
            }
        }

        private static bool IsCodexRunning()
        {
            return Process.GetProcessesByName("Codex").Length > 0 || Process.GetProcessesByName("codex").Length > 0;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.Clear(Color.FromArgb(18, 22, 27));

            using (var frame = new Bitmap(DesignWidth, DesignHeight))
            using (var g = Graphics.FromImage(frame))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                RenderDashboard(g);

                e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                e.Graphics.DrawImage(frame, ClientRectangle);
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.FromArgb(18, 22, 27));
        }

        private void RenderDashboard(Graphics g)
        {
            var bounds = new Rectangle(0, 0, DesignWidth, DesignHeight);
            using (var brush = new LinearGradientBrush(bounds, Color.FromArgb(18, 22, 27), Color.FromArgb(30, 38, 46), 35f))
                g.FillRectangle(brush, bounds);

            var panel = bounds;
            DrawFloatingPanel(g, panel);
            DrawHeader(g, panel);
            DrawCentered(g, "Current Project Token Window Left", 10, FontStyle.Bold, Color.FromArgb(86, 224, 231), panel.Left + 62, panel.Top + 110, 300);
            DrawGauge(g, new Rectangle(panel.Left + 62, panel.Top + 136, 300, 300));
            DrawMetrics(g, new Rectangle(panel.Left + 410, panel.Top + 136, panel.Width - 446, 318));
            DrawFooter(g, panel);
            if (showInfoOverlay) DrawInfoOverlay(g, panel);
            DrawWindowControls(g);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            var point = ToDesignPoint(e.Location);
            if (closeButton.Contains(point))
            {
                Close();
                return;
            }
            if (minimizeButton.Contains(point))
            {
                WindowState = FormWindowState.Minimized;
                return;
            }
            if (e.Button == MouseButtons.Right)
            {
                ToggleInfoOverlay();
                return;
            }
            if (e.Button == MouseButtons.Left && showInfoOverlay)
            {
                showInfoOverlay = false;
                Invalidate();
                return;
            }
            if (e.Button == MouseButtons.Left && point.Y < 74)
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, 0x2, 0);
            }
        }

        protected override void WndProc(ref Message m)
        {
            const int wmNcHitTest = 0x84;
            const int wmEraseBackground = 0x14;
            const int wmSizing = 0x214;
            if (m.Msg == wmEraseBackground)
            {
                m.Result = (IntPtr)1;
                return;
            }

            if (m.Msg == wmSizing)
            {
                LockAspectRatio(m);
                m.Result = (IntPtr)1;
                return;
            }

            if (m.Msg == wmNcHitTest)
            {
                var hit = HitTestResizeZone(m.LParam);
                if (hit != 0) m.Result = (IntPtr)hit;
                else m.Result = (IntPtr)1;
                return;
            }

            base.WndProc(ref m);
        }

        private int HitTestResizeZone(IntPtr lParam)
        {
            var raw = lParam.ToInt64();
            var screenPoint = new Point((short)(raw & 0xffff), (short)((raw >> 16) & 0xffff));
            var clientPoint = PointToClient(screenPoint);
            var grip = 18;

            if (clientPoint.X < 0 || clientPoint.Y < 0 || clientPoint.X > ClientSize.Width || clientPoint.Y > ClientSize.Height)
                return 0;

            var left = clientPoint.X <= grip;
            var right = clientPoint.X >= ClientSize.Width - grip;
            var top = clientPoint.Y <= grip;
            var bottom = clientPoint.Y >= ClientSize.Height - grip;

            if (left && top) return 13;
            if (right && top) return 14;
            if (left && bottom) return 16;
            if (right && bottom) return 17;
            if (left) return 10;
            if (right) return 11;
            if (top) return 12;
            if (bottom) return 15;
            return 0;
        }

        private Point ToDesignPoint(Point point)
        {
            var x = (int)(point.X * DesignWidth / Math.Max(1f, ClientSize.Width));
            var y = (int)(point.Y * DesignHeight / Math.Max(1f, ClientSize.Height));
            return new Point(x, y);
        }

        private static void LockAspectRatio(Message m)
        {
            var edge = m.WParam.ToInt32();
            var rect = (NativeRect)Marshal.PtrToStructure(m.LParam, typeof(NativeRect));
            var width = Math.Max(1, rect.Right - rect.Left);
            var height = Math.Max(1, rect.Bottom - rect.Top);
            var newWidth = width;
            var newHeight = height;

            if (edge == 1 || edge == 2)
            {
                newHeight = (int)Math.Round(width / DesignAspect);
                rect.Bottom = rect.Top + newHeight;
            }
            else if (edge == 3 || edge == 6)
            {
                newWidth = (int)Math.Round(height * DesignAspect);
                rect.Right = rect.Left + newWidth;
            }
            else
            {
                newHeight = (int)Math.Round(width / DesignAspect);
                if (edge == 4 || edge == 5) rect.Top = rect.Bottom - newHeight;
                else rect.Bottom = rect.Top + newHeight;
            }

            Marshal.StructureToPtr(rect, m.LParam, true);
        }

        private void DrawFloatingPanel(Graphics g, Rectangle panel)
        {
            FillRoundRect(g, panel, 0, Color.FromArgb(232, 28, 34, 41));
            using (var cyan = new SolidBrush(Color.FromArgb(35, 55, 204, 218)))
                g.FillEllipse(cyan, panel.Right - 255, panel.Top - 110, 330, 205);
            using (var path = Rounded(Rectangle.Inflate(panel, -2, -2), 18))
            using (var shade = new LinearGradientBrush(panel, Color.FromArgb(0, 0, 0, 0), Color.FromArgb(82, 0, 0, 0), 90f))
                g.FillPath(shade, path);

            using (var path = Rounded(Rectangle.Inflate(panel, -2, -2), 18))
            using (var pen = new Pen(Color.FromArgb(64, 230, 242, 248), 2))
                g.DrawPath(pen, path);

            using (var path = Rounded(new Rectangle(panel.Left + 2, panel.Top + 2, panel.Width - 4, 92), 18))
            using (var brush = new LinearGradientBrush(panel, Color.FromArgb(42, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                g.FillPath(brush, path);
        }

        private void DrawHeader(Graphics g, Rectangle panel)
        {
            DrawText(g, "Token Watch", 24, FontStyle.Bold, Color.White, panel.Left + 30, panel.Top + 24);
            DrawTextFit(g, status, 10, FontStyle.Regular, Color.FromArgb(168, 180, 190), new Rectangle(panel.Left + 32, panel.Top + 61, panel.Width - 220, 26));
        }

        private void DrawGauge(Graphics g, Rectangle rect)
        {
            var percent = snapshot.ContextPercent;
            using (var pen = new Pen(Color.FromArgb(48, 255, 255, 255), 24))
                g.DrawArc(pen, Rectangle.Inflate(rect, -18, -18), -90, 360);
            using (var pen = new Pen(percent > .82 ? Color.FromArgb(255, 255, 119, 92) : Color.FromArgb(255, 60, 213, 224), 24))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawArc(pen, Rectangle.Inflate(rect, -18, -18), -90, Math.Max(2, (int)(360 * percent)));
            }

            var remaining = Math.Max(0, snapshot.ContextWindow - snapshot.CurrentContextTokens);
            var settings = snapshot.ReasoningSetting.Length > 0 ? snapshot.ReasoningSetting : "unknown";
            DrawCenteredTall(g, FormatInt(remaining), 31, FontStyle.Bold, Color.White, rect.Left, rect.Top + 104, rect.Width, 56);
            DrawPill(g, "Reasoning " + settings, rect.Left + 82, rect.Top + 74, 136, Color.FromArgb(40, 205, 224, 229));
            DrawCentered(g, "tokens left this request", 10, FontStyle.Regular, Color.FromArgb(170, 182, 193), rect.Left, rect.Top + 174, rect.Width);
            DrawCentered(g, Math.Round(percent * 100).ToString(CultureInfo.InvariantCulture) + "% of context window used", 10, FontStyle.Bold, Color.FromArgb(60, 213, 224), rect.Left, rect.Top + 206, rect.Width);
        }

        private void DrawMetrics(Graphics g, Rectangle rect)
        {
            var colW = (rect.Width - 16) / 2;
            MetricCard(g, new Rectangle(rect.Left, rect.Top, colW, 118), "Current Project Token Used", FormatInt(snapshot.CurrentContextTokens), "tokens used this request");
            MetricCard(g, new Rectangle(rect.Left + colW + 16, rect.Top, colW, 118), "Current Project Token Max", FormatInt(snapshot.ContextWindow), "max tokens per request");
            var bottomY = rect.Top + 136;
            var thinkingW = 132;
            var rateW = (rect.Width - thinkingW - 32) / 2;
            MetricCard(g, new Rectangle(rect.Left, bottomY, thinkingW, 118), "Thinking", snapshot.EstimatedThinking, "estimated time left");
            MetricCard(g, new Rectangle(rect.Left + thinkingW + 16, bottomY, rateW, 118), "5h quota", snapshot.FiveHourSummary, "rate limit left");
            MetricCard(g, new Rectangle(rect.Left + thinkingW + rateW + 32, bottomY, rateW, 118), "Weekly quota", snapshot.WeeklySummary, "rate limit left");
            DrawSparkline(g, new Rectangle(rect.Left, rect.Bottom - 58, rect.Width, 58));
        }

        private void MetricCard(Graphics g, Rectangle rect, string label, string value, string caption)
        {
            FillRoundRect(g, rect, 16, Color.FromArgb(122, 40, 47, 56));
            var inner = Rectangle.Inflate(rect, -18, -14);
            DrawTextFit(g, label, 10, FontStyle.Bold, Color.FromArgb(86, 224, 231), new Rectangle(inner.Left, rect.Top + 14, inner.Width, 24));
            DrawValueFit(g, value, 20, FontStyle.Bold, Color.White, new Rectangle(inner.Left, rect.Top + 43, inner.Width, 34));
            DrawTextFit(g, caption, 9, FontStyle.Regular, Color.FromArgb(156, 169, 180), new Rectangle(inner.Left, rect.Bottom - 31, inner.Width, 22));
        }

        private void DrawSparkline(Graphics g, Rectangle rect)
        {
            FillRoundRect(g, rect, 12, Color.FromArgb(90, 40, 47, 56));
            DrawText(g, "30 day usage", 9, FontStyle.Regular, Color.FromArgb(156, 169, 180), rect.Left + 14, rect.Top + 7);
            if (snapshot.DailyTotals.Length == 0) return;
            DrawTextFit(g, "today " + FormatCompact(snapshot.DailyTotals[snapshot.DailyTotals.Length - 1]), 8, FontStyle.Bold, Color.FromArgb(86, 224, 231), new Rectangle(rect.Right - 96, rect.Top + 7, 82, 18));

            var chart = new Rectangle(rect.Left + 14, rect.Top + 25, rect.Width - 28, 22);
            var max = Math.Max(1, snapshot.DailyTotals.Max());
            if (max <= 1)
            {
                DrawTextFit(g, "No daily history yet", 8, FontStyle.Regular, Color.FromArgb(126, 139, 150), new Rectangle(rect.Left + 14, rect.Top + 29, rect.Width - 28, 18));
                return;
            }
            using (var gridPen = new Pen(Color.FromArgb(28, 210, 226, 234), 1))
            {
                g.DrawLine(gridPen, chart.Left, chart.Top + chart.Height / 2, chart.Right, chart.Top + chart.Height / 2);
                g.DrawLine(gridPen, chart.Left, chart.Bottom, chart.Right, chart.Bottom);
            }

            var count = snapshot.DailyTotals.Length;
            var gap = 2;
            var barW = Math.Max(2, (chart.Width - (count - 1) * gap) / count);
            var start = DateTime.Today.AddDays(-(count - 1));
            for (var i = 0; i < count; i++)
            {
                var value = snapshot.DailyTotals[i];
                var h = Math.Max(value > 0 ? 2 : 1, (int)(value * chart.Height / max));
                var x = chart.Left + i * (barW + gap);
                var y = chart.Bottom - h;
                var today = i == count - 1;
                var alpha = today ? 235 : 92 + (int)(78 * value / (double)max);
                using (var brush = new SolidBrush(Color.FromArgb(alpha, 60, 213, 224)))
                    g.FillRectangle(brush, x, y, barW, h);

                var day = start.AddDays(i).DayOfWeek.ToString().Substring(0, 1);
                var labelColor = today ? Color.FromArgb(86, 224, 231) : Color.FromArgb(112, 127, 140);
                DrawCenteredFit(g, day, 6, FontStyle.Bold, labelColor, new Rectangle(x - 1, chart.Bottom + 2, barW + 2, 9));
            }
        }

        private void DrawFooter(Graphics g, Rectangle panel)
        {
            var stamp = snapshot.PolledAt == DateTime.MinValue ? "not polled yet" : "polled " + snapshot.PolledAt.ToLocalTime().ToString("h:mm tt", CultureInfo.CurrentCulture);
            DrawTextFit(g, stamp + " - Estimates change as Codex writes new log events.", 9, FontStyle.Regular, Color.FromArgb(126, 139, 150), new Rectangle(panel.Right - 430, panel.Bottom - 35, 392, 24));
            DrawTextFit(g, "Made by Jason Cohen  |  Tokan Gas Meter V1", 8, FontStyle.Regular, Color.FromArgb(96, 110, 122), new Rectangle(panel.Left + 16, panel.Bottom - 25, 310, 18));
        }

        private void DrawInfoOverlay(Graphics g, Rectangle panel)
        {
            using (var dim = new SolidBrush(Color.FromArgb(178, 8, 12, 16)))
                g.FillRectangle(dim, panel);

            var box = new Rectangle(panel.Left + 58, panel.Top + 78, panel.Width - 116, panel.Height - 126);
            FillRoundRect(g, box, 18, Color.FromArgb(245, 32, 39, 48));
            using (var path = Rounded(box, 18))
            using (var pen = new Pen(Color.FromArgb(120, 60, 213, 224), 2))
                g.DrawPath(pen, path);

            DrawText(g, "Info", 19, FontStyle.Bold, Color.White, box.Left + 24, box.Top + 18);
            DrawTextFit(g, "Right-click anywhere to hide. These are estimates from local Codex session logs.", 9, FontStyle.Regular, Color.FromArgb(158, 174, 186), new Rectangle(box.Left + 78, box.Top + 26, box.Width - 118, 20));

            var left = new Rectangle(box.Left + 24, box.Top + 64, (box.Width - 62) / 2, box.Height - 88);
            var right = new Rectangle(left.Right + 14, left.Top, left.Width, left.Height);

            DrawInfoBlock(g, left, "What The Numbers Mean",
                "Current Project Token Window Left: how many tokens remain before the latest Codex request reaches the model context window.\n\n" +
                "Current Project Token Used: tokens used by the latest Codex request. This is not the all-time project total.\n\n" +
                "Current Project Token Max: the model context window, currently read from model_context_window.\n\n" +
                "5h quota and Weekly quota: Codex rate-limit buckets reported by the latest token_count event.");

            DrawInfoBlock(g, right, "How It Is Calculated",
                "The app polls every 30 seconds while Codex is running.\n\n" +
                "It reads the newest .jsonl file under %USERPROFILE%\\.codex\\sessions and parses token_count JSON events by field name.\n\n" +
                "Window left = model_context_window minus last_token_usage.total_tokens.\n\n" +
                "30 day usage sums last_token_usage.total_tokens by local calendar day across recent session logs.\n\n" +
                "Why estimates change: Codex writes fresh log events as work continues, so the display updates only when new log data appears.");
        }

        private void DrawInfoBlock(Graphics g, Rectangle rect, string title, string body)
        {
            FillRoundRect(g, rect, 14, Color.FromArgb(116, 40, 47, 56));
            DrawTextFit(g, title, 11, FontStyle.Bold, Color.FromArgb(86, 224, 231), new Rectangle(rect.Left + 16, rect.Top + 14, rect.Width - 32, 24));
            DrawWrappedText(g, body, 8.4f, FontStyle.Regular, Color.FromArgb(190, 202, 212), new Rectangle(rect.Left + 16, rect.Top + 46, rect.Width - 32, rect.Height - 62));
        }

        private void DrawWindowControls(Graphics g)
        {
            using (var pen = new Pen(Color.FromArgb(184, 214, 224, 232), 2))
            {
                g.DrawLine(pen, minimizeButton.Left + 6, minimizeButton.Top + 12, minimizeButton.Right - 6, minimizeButton.Top + 12);
                g.DrawLine(pen, closeButton.Left + 6, closeButton.Top + 6, closeButton.Right - 6, closeButton.Bottom - 6);
                g.DrawLine(pen, closeButton.Right - 6, closeButton.Top + 6, closeButton.Left + 6, closeButton.Bottom - 6);
            }
        }

        private static void FillRoundRect(Graphics g, Rectangle r, int radius, Color color)
        {
            using (var brush = new SolidBrush(color))
            {
                if (radius <= 0)
                {
                    g.FillRectangle(brush, r);
                    return;
                }

                using (var path = Rounded(r, radius))
                    g.FillPath(brush, path);
            }
        }

        private static GraphicsPath Rounded(Rectangle r, int radius)
        {
            var d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private void DrawPill(Graphics g, string text, int x, int y, int w, Color color)
        {
            var rect = new Rectangle(x, y, w, 26);
            FillRoundRect(g, rect, 13, color);
            DrawCenteredFit(g, text, 8, FontStyle.Bold, Color.FromArgb(222, 247, 250), new Rectangle(x + 8, y + 5, w - 16, 18));
        }

        private void DrawText(Graphics g, string text, float size, FontStyle style, Color color, int x, int y)
        {
            using (var font = new Font("Segoe UI", size, style))
            using (var brush = new SolidBrush(color))
                g.DrawString(text, font, brush, x, y);
        }

        private void DrawWrappedText(Graphics g, string text, float size, FontStyle style, Color color, Rectangle rect)
        {
            using (var font = new Font("Segoe UI", size, style))
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat { Trimming = StringTrimming.None, LineAlignment = StringAlignment.Near })
                g.DrawString(text, font, brush, rect, format);
        }

        private void DrawTextFit(Graphics g, string text, float size, FontStyle style, Color color, Rectangle rect)
        {
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat { Trimming = StringTrimming.None, FormatFlags = StringFormatFlags.NoWrap })
            {
                var fontSize = size;
                Font font = null;
                try
                {
                    while (fontSize >= 6)
                    {
                        if (font != null) font.Dispose();
                        font = new Font("Segoe UI", fontSize, style);
                        if (g.MeasureString(text, font).Width <= rect.Width + 2)
                            break;
                        fontSize -= .5f;
                    }
                    if (font == null) font = new Font("Segoe UI", 6, style);
                    g.DrawString(text, font, brush, rect, format);
                }
                finally
                {
                    if (font != null) font.Dispose();
                }
            }
        }

        private void DrawCenteredFit(Graphics g, string text, float size, FontStyle style, Color color, Rectangle rect)
        {
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.None, FormatFlags = StringFormatFlags.NoWrap })
            {
                var fontSize = size;
                Font font = null;
                try
                {
                    while (fontSize >= 6)
                    {
                        if (font != null) font.Dispose();
                        font = new Font("Segoe UI", fontSize, style);
                        if (g.MeasureString(text, font).Width <= rect.Width + 2)
                            break;
                        fontSize -= .5f;
                    }
                    if (font == null) font = new Font("Segoe UI", 6, style);
                    g.DrawString(text, font, brush, rect, format);
                }
                finally
                {
                    if (font != null) font.Dispose();
                }
            }
        }

        private void DrawValueFit(Graphics g, string text, float maxSize, FontStyle style, Color color, Rectangle rect)
        {
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat { Trimming = StringTrimming.None, FormatFlags = StringFormatFlags.NoWrap })
            {
                var size = maxSize;
                Font font = null;
                try
                {
                    while (size > 10)
                    {
                        if (font != null) font.Dispose();
                        font = new Font("Segoe UI", size, style);
                        if (g.MeasureString(text, font).Width <= rect.Width + 2)
                            break;
                        size -= 1;
                    }
                    g.DrawString(text, font, brush, rect, format);
                }
                finally
                {
                    if (font != null) font.Dispose();
                }
            }
        }

        private void DrawCentered(Graphics g, string text, float size, FontStyle style, Color color, int x, int y, int width)
        {
            using (var font = new Font("Segoe UI", size, style))
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat { Alignment = StringAlignment.Center })
                g.DrawString(text, font, brush, new RectangleF(x, y, width, 44), format);
        }

        private void DrawCenteredTall(Graphics g, string text, float size, FontStyle style, Color color, int x, int y, int width, int height)
        {
            using (var font = new Font("Segoe UI", size, style))
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(text, font, brush, new RectangleF(x, y, width, height), format);
        }

        private static string FormatInt(long value)
        {
            if (value <= 0) return "-";
            var raw = value.ToString(CultureInfo.InvariantCulture);
            var builder = new StringBuilder(raw);
            for (var i = builder.Length - 3; i > 0; i -= 3)
                builder.Insert(i, ',');
            return builder.ToString();
        }

        private static string FormatCompact(long value)
        {
            if (value <= 0) return "0";
            if (value >= 1000000) return Math.Round(value / 1000000d, 1).ToString("0.#", CultureInfo.InvariantCulture) + "M";
            if (value >= 1000) return Math.Round(value / 1000d).ToString(CultureInfo.InvariantCulture) + "K";
            return value.ToString(CultureInfo.InvariantCulture);
        }

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }
    }

    internal sealed class TokenLogReader
    {
        private readonly string codexHome;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private readonly Regex effortRegex = new Regex("model_reasoning_effort\\s*=\\s*\"(?<value>[^\"]+)\"", RegexOptions.Compiled);

        public TokenLogReader()
        {
            codexHome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
        }

        public TokenSnapshot ReadLatest()
        {
            var sessions = Path.Combine(codexHome, "sessions");
            if (!Directory.Exists(sessions))
                return TokenSnapshot.Empty;

            var file = Directory.GetFiles(sessions, "*.jsonl", SearchOption.AllDirectories)
                .Select(p => new FileInfo(p))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();

            if (file == null)
                return TokenSnapshot.Empty;

            var lines = TailLines(file.FullName, 900);
            var tokenLines = lines.Where(l => l.Contains("\"token_count\"")).ToArray();
            if (tokenLines.Length == 0)
                return TokenSnapshot.Empty.WithSource(file.FullName);

            var latest = tokenLines[tokenLines.Length - 1];
            var snap = ParseTokenLine(latest);
            snap.SourceFile = file.FullName;
            snap.LastUpdated = file.LastWriteTimeUtc;
            snap.PolledAt = DateTime.UtcNow;
            snap.ReasoningSetting = ReadReasoningSetting(file.FullName);
            snap.RecentTotals = tokenLines.Skip(Math.Max(0, tokenLines.Length - 18)).Select(l => ParseTokenLine(l).CurrentContextTokens).Where(v => v > 0).ToArray();
            snap.DailyTotals = ReadDailyTotals(sessions);
            snap.Found = true;
            snap.EstimatedThinking = EstimateThinking(snap);
            snap.FiveHourSummary = EstimateRateSummary(snap.FiveHourUsedPercent, snap.FiveHourWindowMinutes, snap.FiveHourResetUnix);
            snap.WeeklySummary = EstimateRateSummary(snap.WeeklyUsedPercent, snap.WeeklyWindowMinutes, snap.WeeklyResetUnix);
            return snap;
        }

        private TokenSnapshot ParseTokenLine(string line)
        {
            var snap = TokenSnapshot.Empty;
            try
            {
                var root = AsDict(json.DeserializeObject(line));
                var payload = GetDict(root, "payload");
                var info = GetDict(payload, "info");
                var totalUsage = GetDict(info, "total_token_usage");
                var lastUsage = GetDict(info, "last_token_usage");
                var rateLimits = GetDict(payload, "rate_limits");
                var primary = GetDict(rateLimits, "primary");
                var secondary = GetDict(rateLimits, "secondary");

                snap.TotalTokens = GetLong(totalUsage, "total_tokens");
                snap.CurrentContextTokens = GetLong(lastUsage, "total_tokens");
                snap.ReasoningTokens = GetLong(lastUsage, "reasoning_output_tokens");
                snap.ContextWindow = GetLong(info, "model_context_window");
                snap.FiveHourUsedPercent = GetDouble(primary, "used_percent");
                snap.FiveHourWindowMinutes = GetLong(primary, "window_minutes");
                snap.FiveHourResetUnix = GetLong(primary, "resets_at");
                snap.WeeklyUsedPercent = GetDouble(secondary, "used_percent");
                snap.WeeklyWindowMinutes = GetLong(secondary, "window_minutes");
                snap.WeeklyResetUnix = GetLong(secondary, "resets_at");
            }
            catch
            {
                snap = ParseTokenLineFallback(line);
            }
            if (snap.ContextWindow == 0) snap.ContextWindow = 258400;
            if (snap.CurrentContextTokens == 0) snap.CurrentContextTokens = Math.Min(snap.TotalTokens, snap.ContextWindow);
            return snap;
        }

        private TokenSnapshot ParseTokenLineFallback(string line)
        {
            var snap = TokenSnapshot.Empty;
            snap.TotalTokens = ParseObjectLong(line, "total_token_usage", "total_tokens");
            snap.CurrentContextTokens = ParseObjectLong(line, "last_token_usage", "total_tokens");
            snap.ReasoningTokens = ParseObjectLong(line, "last_token_usage", "reasoning_output_tokens");
            snap.ContextWindow = ParseLongAfter(line, "model_context_window");
            snap.FiveHourUsedPercent = ParseObjectDouble(line, "primary", "used_percent");
            snap.FiveHourWindowMinutes = ParseObjectLong(line, "primary", "window_minutes");
            snap.FiveHourResetUnix = ParseObjectLong(line, "primary", "resets_at");
            snap.WeeklyUsedPercent = ParseObjectDouble(line, "secondary", "used_percent");
            snap.WeeklyWindowMinutes = ParseObjectLong(line, "secondary", "window_minutes");
            snap.WeeklyResetUnix = ParseObjectLong(line, "secondary", "resets_at");
            return snap;
        }

        private long[] ReadDailyTotals(string sessions)
        {
            var days = 30;
            var totals = new long[days];
            var firstDay = DateTime.Today.AddDays(-(days - 1));
            try
            {
                foreach (var path in Directory.GetFiles(sessions, "*.jsonl", SearchOption.AllDirectories))
                {
                    var info = new FileInfo(path);
                    if (info.LastWriteTime < firstDay.AddDays(-1)) continue;
                    foreach (var line in ReadSharedLines(path))
                    {
                        if (!line.Contains("\"token_count\"")) continue;
                        var date = ReadEventDate(line, info.LastWriteTime);
                        var index = (int)(date.Date - firstDay).TotalDays;
                        if (index < 0 || index >= days) continue;
                        totals[index] += ParseTokenLine(line).CurrentContextTokens;
                    }
                }
            }
            catch
            {
            }
            return totals;
        }

        private static string[] ReadSharedLines(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream))
            {
                return reader.ReadToEnd()
                    .Split(new[] { "\r\n", "\n" }, StringSplitOptions.None)
                    .Where(line => line.Length > 0)
                    .ToArray();
            }
        }

        private DateTime ReadEventDate(string line, DateTime fallback)
        {
            try
            {
                var root = AsDict(json.DeserializeObject(line));
                if (!root.ContainsKey("timestamp") || root["timestamp"] == null) return fallback.Date;
                DateTime parsed;
                if (DateTime.TryParse(Convert.ToString(root["timestamp"], CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed))
                    return parsed.ToLocalTime().Date;
            }
            catch
            {
            }
            return fallback.Date;
        }

        private string EstimateThinking(TokenSnapshot snap)
        {
            var remaining = Math.Max(0, snap.ContextWindow - snap.CurrentContextTokens);
            var rate = snap.ReasoningSetting == "high" ? 1850 : snap.ReasoningSetting == "medium" ? 1150 : 650;
            if (remaining <= 0) return "near limit";
            var minutes = Math.Max(1, remaining / rate);
            return minutes >= 60 ? (minutes / 60) + "h " + (minutes % 60) + "m" : minutes + " min";
        }

        private string EstimateRateSummary(double usedPercent, long windowMinutes, long resetUnix)
        {
            if (usedPercent <= 0 || windowMinutes <= 0) return "not seen";
            var remaining = Math.Max(0, Math.Min(100, 100 - usedPercent));
            return Math.Round(remaining).ToString(CultureInfo.InvariantCulture) + "% left";
        }

        private string ReadReasoningSetting(string sourceFile)
        {
            var live = ReadReasoningSettingFromState(sourceFile);
            return live.Length > 0 ? live : ReadReasoningSettingFromConfig();
        }

        private string ReadReasoningSettingFromState(string sourceFile)
        {
            var state = Path.Combine(codexHome, "state_5.sqlite");
            if (!File.Exists(state)) return "";

            var exact = ReadReasoningSettingWithPython(state, sourceFile);
            if (exact.Length > 0) return exact;

            try
            {
                var text = System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(state));
                var needle = Path.GetFileName(sourceFile);
                var index = text.LastIndexOf(needle, StringComparison.OrdinalIgnoreCase);
                if (index < 0) return "";

                var start = Math.Max(0, index - 900);
                var length = Math.Min(text.Length - start, 2200);
                var window = text.Substring(start, length);
                var match = Regex.Match(window, "(xhigh|medium|high|low)", RegexOptions.IgnoreCase);
                return match.Success ? match.Value.ToLowerInvariant() : "";
            }
            catch
            {
                return "";
            }
        }

        private string ReadReasoningSettingWithPython(string statePath, string sourceFile)
        {
            var python = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "codex-runtimes", "codex-primary-runtime", "dependencies", "python", "python.exe");
            if (!File.Exists(python)) return "";

            try
            {
                var script = "import sqlite3,sys;db=sys.argv[1];needle=sys.argv[2];con=sqlite3.connect(db);cur=con.cursor();row=cur.execute(\"select reasoning_effort from threads where rollout_path like ? order by updated_at_ms desc limit 1\",(\"%\"+needle+\"%\",)).fetchone();print(row[0] if row and row[0] else \"\");con.close()";
                var psi = new ProcessStartInfo
                {
                    FileName = python,
                    Arguments = "-c " + QuoteArg(script) + " " + QuoteArg(statePath) + " " + QuoteArg(Path.GetFileName(sourceFile)),
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };

                using (var process = Process.Start(psi))
                {
                    if (process == null) return "";
                    var value = process.StandardOutput.ReadToEnd().Trim().ToLowerInvariant();
                    process.WaitForExit(2500);
                    return IsReasoningValue(value) ? value : "";
                }
            }
            catch
            {
                return "";
            }
        }

        private static string QuoteArg(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private string ReadReasoningSettingFromConfig()
        {
            var config = Path.Combine(codexHome, "config.toml");
            if (!File.Exists(config)) return "";
            var match = effortRegex.Match(File.ReadAllText(config));
            return match.Success ? match.Groups["value"].Value : "";
        }

        private static bool IsReasoningValue(string value)
        {
            return value == "low" || value == "medium" || value == "high" || value == "xhigh";
        }

        private static Dictionary<string, object> AsDict(object value)
        {
            return value as Dictionary<string, object> ?? new Dictionary<string, object>();
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> source, string key)
        {
            if (source == null || !source.ContainsKey(key)) return new Dictionary<string, object>();
            return AsDict(source[key]);
        }

        private static long GetLong(Dictionary<string, object> source, string key)
        {
            if (source == null || !source.ContainsKey(key) || source[key] == null) return 0;
            return ToLong(Convert.ToString(source[key], CultureInfo.InvariantCulture));
        }

        private static double GetDouble(Dictionary<string, object> source, string key)
        {
            if (source == null || !source.ContainsKey(key) || source[key] == null) return 0;
            return ToDouble(Convert.ToString(source[key], CultureInfo.InvariantCulture));
        }

        private static long ParseLongAfter(string line, string key)
        {
            var m = Regex.Match(line, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(?<value>[0-9.]+)");
            return m.Success ? ToLong(m.Groups["value"].Value) : 0;
        }

        private static long ParseObjectLong(string line, string objectName, string key)
        {
            return ToLong(ParseObjectValue(line, objectName, key));
        }

        private static double ParseObjectDouble(string line, string objectName, string key)
        {
            return ToDouble(ParseObjectValue(line, objectName, key));
        }

        private static string ParseObjectValue(string line, string objectName, string key)
        {
            var objectMatch = Regex.Match(line, "\"" + Regex.Escape(objectName) + "\"\\s*:\\s*\\{(?<body>.*?)\\}", RegexOptions.Singleline);
            if (!objectMatch.Success) return "";
            var valueMatch = Regex.Match(objectMatch.Groups["body"].Value, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(?<value>[0-9.]+)");
            return valueMatch.Success ? valueMatch.Groups["value"].Value : "";
        }

        private static long ToLong(string value)
        {
            long result;
            long.TryParse(value.Split('.')[0], NumberStyles.Any, CultureInfo.InvariantCulture, out result);
            return result;
        }

        private static double ToDouble(string value)
        {
            double result;
            double.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out result);
            return result;
        }

        private static string[] TailLines(string path, int maxLines)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream))
            {
                return reader.ReadToEnd()
                    .Split(new[] { "\r\n", "\n" }, StringSplitOptions.None)
                    .Where(line => line.Length > 0)
                    .Reverse()
                    .Take(maxLines)
                    .Reverse()
                    .ToArray();
            }
        }
    }

    internal struct TokenSnapshot
    {
        public static readonly TokenSnapshot Empty = new TokenSnapshot
        {
            ContextWindow = 258400,
            RecentTotals = new long[0],
            DailyTotals = new long[0],
            EstimatedThinking = "-",
            FiveHourSummary = "-",
            WeeklySummary = "-",
            ReasoningSetting = ""
        };

        public bool Found;
        public long TotalTokens;
        public long CurrentContextTokens;
        public long ReasoningTokens;
        public long ContextWindow;
        public double FiveHourUsedPercent;
        public long FiveHourWindowMinutes;
        public long FiveHourResetUnix;
        public double WeeklyUsedPercent;
        public long WeeklyWindowMinutes;
        public long WeeklyResetUnix;
        public string EstimatedThinking;
        public string FiveHourSummary;
        public string WeeklySummary;
        public string ReasoningSetting;
        public string SourceFile;
        public DateTime LastUpdated;
        public DateTime PolledAt;
        public long[] RecentTotals;
        public long[] DailyTotals;

        public double ContextPercent
        {
            get { return ContextWindow <= 0 ? 0 : Math.Min(1, Math.Max(0, (double)CurrentContextTokens / ContextWindow)); }
        }

        public TokenSnapshot WithSource(string source)
        {
            SourceFile = source;
            return this;
        }
    }
}
