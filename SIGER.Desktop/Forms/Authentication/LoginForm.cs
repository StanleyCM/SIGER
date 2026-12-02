using System.ComponentModel.DataAnnotations;
using System.Drawing.Drawing2D;
using System.Reflection;
using SIGER.Desktop.Controls;
using SIGER.Desktop.DesignSystem;
using SIGER.Desktop.Services;

namespace SIGER.Desktop.Forms.Authentication;

internal sealed class LoginForm : Form
{
    private readonly AuthApiService auth;
    private readonly SigerTextBox email = new()
    {
        AccessibleName = "Correo electrónico",
        MaxLength = 150,
        PlaceholderText = "correo@restaurante.com"
    };
    private readonly SigerTextBox password = new(passwordField: true)
    {
        AccessibleName = "Contraseña",
        PlaceholderText = "Ingresa tu contraseña"
    };
    private readonly SigerButton signIn = new("Iniciar sesión", SigerButtonVariant.Primary)
    {
        TrailingIcon = SigerIcon.ArrowRight,
        CornerRadius = ThemeMetrics.RadiusSm,
        Height = 44,
        MinimumSize = new Size(0, 44)
    };
    private readonly SigerBanner feedback = new();
    private CancellationTokenSource? pendingLogin;

    internal event EventHandler? Authenticated;

    internal LoginForm(AuthApiService auth, string? notice = null)
    {
        this.auth = auth;
        Text = "Iniciar sesión | Superior Kitchen Essentials";
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(780, 520);
        ClientSize = new Size(960, 580);
        Font = ThemeTypography.Body;
        BackColor = ThemeColors.Surface;
        DoubleBuffered = true;

        var split = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
        split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        split.Controls.Add(new BrandAtmospherePanel { Dock = DockStyle.Fill, Margin = Padding.Empty }, 0, 0);
        split.Controls.Add(BuildSignInArea(), 1, 0);
        Controls.Add(split);

        if (!string.IsNullOrWhiteSpace(notice))
            ShowFeedback(notice, isError: false);

        AcceptButton = signIn;
        ActiveControl = email.InnerTextBox;

        email.TextChanged += (_, _) => ClearFieldErrors();
        password.TextChanged += (_, _) => ClearFieldErrors();
        signIn.Click += SignInAsync;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!e.Cancel) pendingLogin?.Cancel();
    }

    private Control BuildSignInArea()
    {
        // Superficie Marfil directa y limpia, sin tarjeta anidada innecesaria.
        var host = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = ThemeColors.Surface,
            Padding = new Padding(44, 24, 44, 24),
            Margin = Padding.Empty
        };
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        host.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        host.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        host.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        var form = new TableLayoutPanel
        {
            ColumnCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.None,
            MinimumSize = new Size(340, 0),
            MaximumSize = new Size(380, 0),
            BackColor = ThemeColors.Surface,
            Margin = Padding.Empty
        };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var title = new Label
        {
            Text = "Inicia sesión",
            Font = ThemeTypography.HeroTitle,
            ForeColor = ThemeColors.Ink,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 4)
        };
        form.Controls.Add(title);

        var subtitle = new Label
        {
            Text = "Accede con tu cuenta de empleado para comenzar el turno.",
            Font = ThemeTypography.Body,
            ForeColor = ThemeColors.Muted,
            AutoSize = true,
            MaximumSize = new Size(360, 0),
            Margin = new Padding(0, 0, 0, 20)
        };
        form.Controls.Add(subtitle);

        form.Controls.Add(new Panel
        {
            Dock = DockStyle.Top,
            Height = 1,
            BackColor = ThemeColors.Line,
            Margin = new Padding(0, 0, 0, 22)
        });

        AddField(form, "&Correo electrónico", email, bottomMargin: 16);
        AddField(form, "Contra&seña", password, bottomMargin: 18);

        feedback.Dock = DockStyle.Top;
        feedback.Margin = new Padding(0, 0, 0, 12);
        form.Controls.Add(feedback);

        signIn.Dock = DockStyle.Top;
        signIn.Margin = new Padding(0, 4, 0, 0);
        form.Controls.Add(signIn);

        var footerNote = new Label
        {
            Text = "Superior Kitchen Essentials  ·  SIGER Desktop",
            Font = ThemeTypography.Small,
            ForeColor = ThemeColors.Muted,
            AutoSize = true,
            Margin = new Padding(0, 22, 0, 0)
        };
        form.Controls.Add(footerNote);

        host.Controls.Add(form, 0, 1);
        return host;
    }

    private static void AddField(TableLayoutPanel form, string caption, SigerTextBox input, int bottomMargin)
    {
        var label = new Label
        {
            Text = caption,
            Font = ThemeTypography.Strong,
            ForeColor = ThemeColors.InkSoft,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 6)
        };
        form.Controls.Add(label);

        input.Dock = DockStyle.Top;
        input.Width = 360;
        input.Margin = new Padding(0, 0, 0, bottomMargin);
        form.Controls.Add(input);
    }

    private void ClearFieldErrors()
    {
        if (email.HasError) email.HasError = false;
        if (password.HasError) password.HasError = false;
    }

    private async void SignInAsync(object? sender, EventArgs e)
    {
        if (pendingLogin is not null) return;

        var trimmedEmail = email.Text.Trim();
        if (!new EmailAddressAttribute().IsValid(trimmedEmail) || trimmedEmail.Length == 0)
        {
            email.HasError = true;
            ShowFeedback("Escribe un correo electrónico válido.", isError: true);
            email.Focus();
            return;
        }

        if (string.IsNullOrWhiteSpace(password.Text))
        {
            password.HasError = true;
            ShowFeedback("Escribe tu contraseña.", isError: true);
            password.Focus();
            return;
        }

        using var request = new CancellationTokenSource();
        pendingLogin = request;
        ClearFieldErrors();
        SetBusy(true);
        feedback.Clear();

        var authenticated = false;
        try
        {
            await auth.SignInAsync(email.Text, password.Text, request.Token);
            authenticated = !request.IsCancellationRequested;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (ApiException exception)
        {
            if (!request.IsCancellationRequested)
                ShowFeedback(exception.Message, isError: true);
        }
        finally
        {
            pendingLogin = null;
            if (!IsDisposed)
            {
                password.Clear();
                password.UseSystemPasswordChar = true;
                SetBusy(false);
            }
        }

        if (authenticated && !IsDisposed)
            Authenticated?.Invoke(this, EventArgs.Empty);
        else if (!IsDisposed)
            password.Focus();
    }

    private void SetBusy(bool busy)
    {
        email.Enabled = !busy;
        password.Enabled = !busy;
        signIn.Enabled = !busy;
        signIn.IsLoading = busy;
        signIn.Text = busy ? "Iniciando sesión" : "Iniciar sesión";
        UseWaitCursor = busy;
    }

    private void ShowFeedback(string message, bool isError)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            feedback.Clear();
            return;
        }

        feedback.ShowMessage(message, isError ? SigerBannerTone.Error : SigerBannerTone.Info);
    }

    private sealed class BrandAtmospherePanel : Panel
    {
        private readonly Image? backgroundPhoto;

        internal BrandAtmospherePanel()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            DoubleBuffered = true;
            BackColor = ThemeColors.Espresso;
            backgroundPhoto = LoadEmbeddedPhoto();
        }

        private static Image? LoadEmbeddedPhoto()
        {
            try
            {
                var assembly = Assembly.GetExecutingAssembly();
                var resourceName = assembly.GetManifestResourceNames()
                    .FirstOrDefault(n => n.EndsWith("login-atmosphere.jpg", StringComparison.OrdinalIgnoreCase));
                if (resourceName is null) return null;

                using var stream = assembly.GetManifestResourceStream(resourceName);
                if (stream is null) return null;

                using var ms = new MemoryStream();
                stream.CopyTo(ms);
                ms.Position = 0;
                return Image.FromStream(ms);
            }
            catch
            {
                return null;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            using (var baseBrush = new SolidBrush(ThemeColors.Espresso))
                g.FillRectangle(baseBrush, ClientRectangle);

            if (backgroundPhoto is not null && Width > 0 && Height > 0)
            {
                var src = ComputeCoverCrop(backgroundPhoto.Size, ClientSize);
                g.DrawImage(backgroundPhoto, ClientRectangle, src, GraphicsUnit.Pixel);
            }

            using (var shade = new LinearGradientBrush(
                ClientRectangle,
                Color.FromArgb(196, 30, 23, 18),
                Color.FromArgb(240, 30, 23, 18),
                LinearGradientMode.Vertical))
            {
                var blend = new ColorBlend(3)
                {
                    Colors =
                    [
                        Color.FromArgb(190, 30, 23, 18),
                        Color.FromArgb(145, 30, 23, 18),
                        Color.FromArgb(242, 30, 23, 18)
                    ],
                    Positions = [0f, 0.50f, 1f]
                };
                shade.InterpolationColors = blend;
                g.FillRectangle(shade, ClientRectangle);
            }

            var padX = ThemeMetrics.Scale(32, DeviceDpi);
            var padBottom = ThemeMetrics.Scale(34, DeviceDpi);
            var contentWidth = Math.Max(160, Width - padX * 2);

            var subtitleHeight = ThemeMetrics.Scale(22, DeviceDpi);
            var subtitleY = Height - padBottom - subtitleHeight;

            var titleHeight = ThemeMetrics.Scale(40, DeviceDpi);
            var titleY = subtitleY - titleHeight + ThemeMetrics.Scale(2, DeviceDpi);

            TextRenderer.DrawText(
                g, "Superior", ThemeTypography.HeroTitle,
                new Rectangle(padX, titleY, contentWidth, titleHeight),
                ThemeColors.OnDark,
                TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.NoPrefix);

            TextRenderer.DrawText(
                g, "KITCHEN ESSENTIALS  ·  SIGER", ThemeTypography.Caption,
                new Rectangle(padX, subtitleY, contentWidth, subtitleHeight),
                ThemeColors.WarmBrown,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        private static Rectangle ComputeCoverCrop(Size imageSize, Size targetSize)
        {
            var imgRatio = (float)imageSize.Width / imageSize.Height;
            var targetRatio = (float)targetSize.Width / targetSize.Height;

            if (imgRatio > targetRatio)
            {
                var cropWidth = (int)MathF.Round(imageSize.Height * targetRatio);
                var x = (imageSize.Width - cropWidth) / 2;
                return new Rectangle(x, 0, cropWidth, imageSize.Height);
            }
            else
            {
                var cropHeight = (int)MathF.Round(imageSize.Width / targetRatio);
                var y = (imageSize.Height - cropHeight) / 2;
                return new Rectangle(0, y, imageSize.Width, cropHeight);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                backgroundPhoto?.Dispose();
            base.Dispose(disposing);
        }
    }
}
