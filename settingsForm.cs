using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace EarthLiveSharp
{
    public partial class settingsForm : Form
    {
        private class SourceItem
        {
            public string Id;
            public string Label;

            public SourceItem(string id, string label)
            {
                Id = id;
                Label = label;
            }

            public override string ToString()
            {
                return Label;
            }
        }

        private static readonly SourceItem[] AllSources = new SourceItem[]
        {
            new SourceItem("himawari_asia", "向日葵 8/9 镜像 (himawari.asia · 原版风格)"),
            new SourceItem("himawari_nict", "向日葵 8/9 官方 (日本 NICT 原站)"),
            new SourceItem("himawari_rammb", "向日葵 9 备用 (RAMMB SLIDER GeoColor)"),
            new SourceItem("goes18_noaa", "NOAA GOES-18 (太平洋/美洲西岸)"),
            new SourceItem("goes19_noaa", "NOAA GOES-19 (美洲东岸)"),
            new SourceItem("custom_mirror", "自定义镜像 (使用下方 URL)")
        };

        private Panel panelSources;
        private CheckedListBox clbSources;
        private Button btnMoveUp;
        private Button btnMoveDown;
        private Button btnSingleOnly;
        private Button btnHimawariOnly;
        private TextBox txtCustomMirror;

        public settingsForm()
        {
            InitializeComponent();
            InitializeSourcePanel();
            Cfg.Load();
        }

        private void InitializeSourcePanel()
        {
            int rightEdge = Math.Max(panel1.Right, Math.Max(panel2.Right, panel3.Right));
            int topEdge = panel1.Top;
            int bottomEdge = Math.Max(panel1.Bottom, Math.Max(panel2.Bottom, panel3.Bottom));
            int panelHeight = Math.Max(260, bottomEdge - topEdge);
            int panelWidth = 340;
            int margin = 12;

            panelSources = new Panel();
            panelSources.BorderStyle = BorderStyle.FixedSingle;
            panelSources.Location = new Point(rightEdge + margin, topEdge);
            panelSources.Size = new Size(panelWidth, panelHeight);

            Label lblTitle = new Label();
            lblTitle.Text = "卫星数据源与容灾优先级（勾选启用，支持单选/多选与排序）";
            lblTitle.AutoSize = false;
            lblTitle.Location = new Point(10, 8);
            lblTitle.Size = new Size(panelWidth - 22, 30);

            clbSources = new CheckedListBox();
            clbSources.CheckOnClick = false;
            clbSources.IntegralHeight = false;
            clbSources.Location = new Point(10, 40);
            clbSources.Size = new Size(panelWidth - 22, Math.Max(110, panelHeight - 155));
            clbSources.SelectedIndexChanged += ClbSources_SelectedIndexChanged;

            int btnY = clbSources.Bottom + 8;
            int btnW = (panelWidth - 38) / 4;
            int btnH = 26;

            btnMoveUp = new Button();
            btnMoveUp.Text = "上移 ↑";
            btnMoveUp.Location = new Point(10, btnY);
            btnMoveUp.Size = new Size(btnW, btnH);
            btnMoveUp.Click += BtnMoveUp_Click;

            btnMoveDown = new Button();
            btnMoveDown.Text = "下移 ↓";
            btnMoveDown.Location = new Point(btnMoveUp.Right + 6, btnY);
            btnMoveDown.Size = new Size(btnW, btnH);
            btnMoveDown.Click += BtnMoveDown_Click;

            btnSingleOnly = new Button();
            btnSingleOnly.Text = "仅选当前";
            btnSingleOnly.Location = new Point(btnMoveDown.Right + 6, btnY);
            btnSingleOnly.Size = new Size(btnW, btnH);
            btnSingleOnly.Click += BtnSingleOnly_Click;

            btnHimawariOnly = new Button();
            btnHimawariOnly.Text = "仅向日葵";
            btnHimawariOnly.Location = new Point(btnSingleOnly.Right + 6, btnY);
            btnHimawariOnly.Size = new Size(btnW, btnH);
            btnHimawariOnly.Click += BtnHimawariOnly_Click;

            Label lblMirror = new Label();
            lblMirror.Text = "自定义镜像 URL（NICT 反代前缀或图片直链）：";
            lblMirror.AutoSize = false;
            lblMirror.Location = new Point(10, btnY + btnH + 10);
            lblMirror.Size = new Size(panelWidth - 22, 18);

            txtCustomMirror = new TextBox();
            txtCustomMirror.Location = new Point(10, lblMirror.Bottom + 4);
            txtCustomMirror.Size = new Size(panelWidth - 22, 23);

            Label lblHint = new Label();
            lblHint.Text = "提示：点击条目选中后可上移/下移；勾选框可多选或点“仅选当前”单选。";
            lblHint.ForeColor = SystemColors.GrayText;
            lblHint.AutoSize = false;
            lblHint.Location = new Point(10, txtCustomMirror.Bottom + 6);
            lblHint.Size = new Size(panelWidth - 22, 28);

            panelSources.Controls.Add(lblTitle);
            panelSources.Controls.Add(clbSources);
            panelSources.Controls.Add(btnMoveUp);
            panelSources.Controls.Add(btnMoveDown);
            panelSources.Controls.Add(btnSingleOnly);
            panelSources.Controls.Add(btnHimawariOnly);
            panelSources.Controls.Add(lblMirror);
            panelSources.Controls.Add(txtCustomMirror);
            panelSources.Controls.Add(lblHint);

            this.Controls.Add(panelSources);
            int targetWidth = panelSources.Right + margin;
            int targetHeight = Math.Max(this.ClientSize.Height, panelSources.Bottom + margin);
            this.ClientSize = new Size(targetWidth, targetHeight);
        }

        private void LoadSourcesUI()
        {
            clbSources.Items.Clear();

            Dictionary<string, SourceItem> map = new Dictionary<string, SourceItem>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < AllSources.Length; i++)
            {
                map[AllSources[i].Id] = AllSources[i];
            }

            List<string> enabledIds = new List<string>();
            string raw = Cfg.source_order ?? "";
            string[] parts = raw.Split(new char[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string id = parts[i].Trim().ToLowerInvariant();
                if (map.ContainsKey(id) && !enabledIds.Contains(id))
                {
                    enabledIds.Add(id);
                }
            }

            if (enabledIds.Count == 0)
            {
                enabledIds.Add("himawari_asia");
                enabledIds.Add("himawari_nict");
                enabledIds.Add("himawari_rammb");
            }

            for (int i = 0; i < enabledIds.Count; i++)
            {
                clbSources.Items.Add(map[enabledIds[i]], true);
            }

            for (int i = 0; i < AllSources.Length; i++)
            {
                if (!enabledIds.Contains(AllSources[i].Id))
                {
                    clbSources.Items.Add(AllSources[i], false);
                }
            }

            if (clbSources.Items.Count > 0)
            {
                clbSources.SelectedIndex = 0;
            }
            txtCustomMirror.Text = Cfg.custom_mirror_url ?? "";
            UpdateSortButtons();
        }

        private void ClbSources_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateSortButtons();
        }

        private void UpdateSortButtons()
        {
            int idx = clbSources.SelectedIndex;
            btnMoveUp.Enabled = idx > 0;
            btnMoveDown.Enabled = idx >= 0 && idx < clbSources.Items.Count - 1;
            btnSingleOnly.Enabled = idx >= 0;
        }

        private void MoveSelectedItem(int delta)
        {
            int idx = clbSources.SelectedIndex;
            int newIdx = idx + delta;
            if (idx < 0 || newIdx < 0 || newIdx >= clbSources.Items.Count) return;

            object item = clbSources.Items[idx];
            bool isChecked = clbSources.GetItemChecked(idx);

            clbSources.Items.RemoveAt(idx);
            clbSources.Items.Insert(newIdx, item);
            clbSources.SetItemChecked(newIdx, isChecked);
            clbSources.SelectedIndex = newIdx;
            UpdateSortButtons();
        }

        private void BtnMoveUp_Click(object sender, EventArgs e)
        {
            MoveSelectedItem(-1);
        }

        private void BtnMoveDown_Click(object sender, EventArgs e)
        {
            MoveSelectedItem(1);
        }

        private void BtnSingleOnly_Click(object sender, EventArgs e)
        {
            int idx = clbSources.SelectedIndex;
            if (idx < 0) return;
            for (int i = 0; i < clbSources.Items.Count; i++)
            {
                clbSources.SetItemChecked(i, i == idx);
            }
        }

        private void BtnHimawariOnly_Click(object sender, EventArgs e)
        {
            for (int i = 0; i < clbSources.Items.Count; i++)
            {
                SourceItem item = clbSources.Items[i] as SourceItem;
                bool isHimawari = item != null && item.Id.StartsWith("himawari_", StringComparison.OrdinalIgnoreCase);
                clbSources.SetItemChecked(i, isHimawari);
            }
        }

        private bool save_config()
        {
            List<string> selectedSources = new List<string>();
            for (int i = 0; i < clbSources.Items.Count; i++)
            {
                if (clbSources.GetItemChecked(i))
                {
                    SourceItem item = clbSources.Items[i] as SourceItem;
                    if (item != null)
                    {
                        selectedSources.Add(item.Id);
                    }
                }
            }

            string mirrorUrl = txtCustomMirror.Text.Trim();
            if (!radioButton_Bing.Checked)
            {
                if (selectedSources.Count == 0)
                {
                    MessageBox.Show("请至少勾选一个卫星数据源！", "EarthLiveSharp", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }
                if (selectedSources.Contains("custom_mirror") && string.IsNullOrEmpty(mirrorUrl))
                {
                    MessageBox.Show("已勾选“自定义镜像”，请填写自定义镜像 URL 或取消勾选。", "EarthLiveSharp", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }
            }

            if (selectedSources.Count > 0)
            {
                Cfg.source_order = string.Join(",", selectedSources.ToArray());
            }
            Cfg.custom_mirror_url = mirrorUrl;

            Cfg.satellite = satellite.Text;
            Cfg.interval = (int)(interval.Value);
            Cfg.zoom = (int)(image_zoom.Value);
            Cfg.autostart = autostart.Checked;
            Cfg.setwallpaper = setwallpaper.Checked;
            Cfg.saveTexture = Save_Texture.Checked;
            Cfg.saveDirectory = Directory_Display.Text;

            if (radioButton_CDN.Checked)
            {
                Cfg.source_selection = 1;
                Cfg.cloud_name = cloud_name.Text;
            }
            else if (radioButton_Bing.Checked)
            {
                Cfg.source_selection = 2;
            }
            else
            {
                Cfg.source_selection = 0;
            }
            switch (image_size.SelectedIndex)
            {
                case 0: Cfg.size = 1; break;
                case 1: Cfg.size = 2; break;
                case 2: Cfg.size = 4; break;
                case 3: Cfg.size = 8; break;
                case 4: Cfg.size = 16; break;
                default: Cfg.size = 1; break;
            }
            Cfg.Save();
            Scrap_wrapper.ResetState();
            Autostart.Set(Cfg.autostart);
            return true;
        }

        private void button3_Click(object sender, EventArgs e)
        {
            save_config();
        }

        private void linkLabel1_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            System.Diagnostics.Process.Start("https://github.com/bitdust/EarthLiveSharp/issues/32");
        }

        private void settingsForm_Load(object sender, EventArgs e)
        {
            Cfg.Load();
            version_number.Text = Cfg.version;
            cloud_name.Text = Cfg.cloud_name;
            autostart.Checked = Cfg.autostart;
            setwallpaper.Checked = Cfg.setwallpaper;
            interval.Value = Cfg.interval;
            image_zoom.Value = Cfg.zoom;
            Save_Texture.Checked = Cfg.saveTexture;
            Directory_Display.Text = Cfg.saveDirectory;
            LoadSourcesUI();

            switch (Cfg.source_selection)
            {
                case 1: radioButton_CDN.Checked = true; break;
                case 2: radioButton_Bing.Checked = true; break;
                default: radioButton_Orgin.Checked = true; break;
            }

            panel3.Enabled = Cfg.saveTexture;

            bool isBing = (Cfg.source_selection == 2);
            satellite.Enabled = !isBing;
            image_size.Enabled = !isBing && (Cfg.satellite == "Himawari8");
            label5.Enabled = !isBing;
            label6.Enabled = !isBing;
            image_zoom.Enabled = !isBing;
            panel2.Enabled = (Cfg.source_selection == 1);
            panelSources.Enabled = !isBing;

            switch (Cfg.satellite)
            {
                case "Himawari8": satellite.SelectedIndex = 0; break;
                case "FengYun4": satellite.SelectedIndex = 1; image_size.Enabled = false; break;
                default: satellite.SelectedIndex = 0; break;
            }

            switch (Cfg.size)
            {
                case 1: image_size.SelectedIndex = 0; break;
                case 2: image_size.SelectedIndex = 1; break;
                case 4: image_size.SelectedIndex = 2; break;
                case 8: image_size.SelectedIndex = 3; break;
                case 16: image_size.SelectedIndex = 4; break;
                default: image_size.SelectedIndex = 0; break;
            }
        }

        private void button1_Click(object sender, EventArgs e)
        {
            if (save_config())
            {
                this.Close();
            }
        }

        private void radioButton_Orgin_CheckedChanged(object sender, EventArgs e)
        {
            if (radioButton_CDN.Checked)
            {
                panel2.Enabled = true;
                panelSources.Enabled = true;
                satellite.Enabled = true;
                label5.Enabled = true;
                label6.Enabled = true;
                image_zoom.Enabled = true;
                image_size.Enabled = (satellite.SelectedIndex == 0);
            }
            else if (radioButton_Bing.Checked)
            {
                panel2.Enabled = false;
                panelSources.Enabled = false;
                satellite.Enabled = false;
                label5.Enabled = false;
                label6.Enabled = false;
                image_zoom.Enabled = false;
                image_size.Enabled = false;
            }
            else
            {
                panel2.Enabled = false;
                panelSources.Enabled = true;
                satellite.Enabled = true;
                label5.Enabled = true;
                label6.Enabled = true;
                image_zoom.Enabled = true;
                image_size.Enabled = (satellite.SelectedIndex == 0);
            }
        }

        private void satellite_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (radioButton_Bing.Checked) return;

            switch (satellite.Text)
            {
                case "Himawari8":
                    image_size.Enabled = true;
                    break;
                case "FengYun4":
                    image_size.Enabled = false;
                    break;
            }
        }

        private void Selected_Directory_Click(object sender, EventArgs e)
        {
            FolderBrowserDialog dialog = new FolderBrowserDialog();
            dialog.Description = "selected Directory";
            if (dialog.ShowDialog() == DialogResult.OK)
            {
                Directory_Display.Text = dialog.SelectedPath;
            }
        }

        private void Save_Texture_CheckedChanged(object sender, EventArgs e)
        {
            panel3.Enabled = Save_Texture.Checked;
        }
    }
}
