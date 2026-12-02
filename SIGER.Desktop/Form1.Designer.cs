namespace SIGER.Desktop
{
    partial class Form1
    {
        /// <summary>
        ///  Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        ///  Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                StopOperationalRead();
                moduleRead?.Cancel();
                moduleRead?.Dispose();
                moduleRead = null;
                foreach (var view in AllViews())
                    if (view.Parent is null)
                        view.Dispose();
                operationalTimer.Dispose();
                components?.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        ///  Required method for Designer support - do not modify
        ///  the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(1280, 780);
            MinimumSize = new Size(960, 620);
            StartPosition = FormStartPosition.CenterScreen;
            Font = SIGER.Desktop.DesignSystem.ThemeTypography.Body;
            BackColor = SIGER.Desktop.DesignSystem.ThemeColors.Canvas;
            Text = "SIGER Desktop | Superior Kitchen Essentials";
        }

        #endregion
    }
}
