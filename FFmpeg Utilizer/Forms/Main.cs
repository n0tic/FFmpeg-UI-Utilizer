#pragma warning disable IDE0044 // Nagging about hasInternet

using FFmpeg_Utilizer.Data;
using FFmpeg_Utilizer.Forms;
using FFmpeg_Utilizer.Modules;
using FFMPEG_Utilizer.Data;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Windows.Forms;

// TODO: Comments
// TODO: ADD libs etc till cut
// TODO: Fix crash on stop update feature...

namespace FFmpeg_Utilizer
{
    public partial class Main : Form
    {
        //Settings
        internal Settings settings = new Settings();

        //Modules
        public NoticeModule notice;

        public UtilityUpdaterModule updater;
        public EncodingProcessor encodingProcessor;
        public M3U8Processor m3u8Processor;
        public CutProcessor cutProcessor;
        public MergeProcessor mergeProcessor;
        public UriRequestsHandler uriRequestHandler;
        public ArgumentsProcesser argumentsProcesser;
        public NormalizeAudioProcesser normalizeAudioProcesser;

        //FFplay process
        private Process PlayProcess;

        // Main's "global" has Internet
        private bool hasInternet = true;

        public bool checkForUpdateButtonOverride = false;

        #region Software Initialization

        public Main()
        {
            InitializeComponent();

            // Initializer for the software.
            SetupSoftware();
        }

        /// <summary>
        /// Set Internet protocols, check connection, start modules and features.
        /// </summary>
        private void SetupSoftware()
        {
            // SecurityProtocol SSL/TSL
            ServicePointManager.Expect100Continue = true; // Not sure if this is needed?
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;

            // Check if software can access internet, set "global" bool
            hasInternet = Core.IsInternetConnectionAvailable();

            // Initialize modules with Main references
            SetupModules();

            // Set Internet features on / off
            SetInternetFeatures();
        }

        /// <summary>
        /// References Main and initializes modules.
        /// </summary>
        private void SetupModules()
        {
            //Init Modules
            Core.main = this;
            notice = new NoticeModule(this);
            notice.CloseNotice();
            encodingProcessor = new EncodingProcessor(this);
            m3u8Processor = new M3U8Processor(this);
            cutProcessor = new CutProcessor(this);
            mergeProcessor = new MergeProcessor(this);
            argumentsProcesser = new ArgumentsProcesser(this);
            normalizeAudioProcesser = new NormalizeAudioProcesser(this);

            // If we have Internet, initialize updater.
            if (hasInternet)
                updater = new UtilityUpdaterModule(this);
        }

        /// <summary>
        /// If no internet connection was detected, disable network features.
        /// </summary>
        private void SetInternetFeatures()
        {
            //If we dont have internet, disable.
            if (!hasInternet)
            {
                hasInternet = false;
                M3U8MainPanel.Dispose();
                Settings_NetPanel.Dispose();
                UpdateMainPanel.Dispose();
                notice.SetNotice("Network features are disabled. No active network connection detected.", NoticeModule.TypeNotice.Info);
            }
        }

        /// <summary>
        /// Main Form Load
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Main_Load(object sender, EventArgs e)
        {
            //notice.SetNotice("This software works best with the 'Libx264' Video Codec and 'AAC' Audio Codec library.", NoticeModule.TypeNotice.Info);

            // If we have determined we have internet; Check for updates.
            if (hasInternet)
                updater.StartUpdateCheckAsync(false, false);

            //Check if default folders exist, or create them.
            SetupFolders();

            //Setup UI Elements.
            SetupUI();
        }

        /// <summary>
        /// This will check if all default folders exist. If they dont, it creates them.
        /// </summary>
        private void SetupFolders()
        {
            //Check if default directory exist.
            if (!Core.DoesAllDefaultDirectoryExist())
                Core.CreateAllDefaultFolders(); // Create folders.
        }

        /// <summary>
        /// Setup by loading and settings default values to UI elements.
        /// </summary>
        private void SetupUI()
        {
            // Add all tabs and references.
            AddTabs();
            // Set first tab active.
            Core.ChangeTab(0);

            // If we are in debug, show the lower buttons to control the notice feature.
            //#if DEBUG
            //            Button1.Visible = true;
            //            Button2.Visible = true;
            //            Button3.Visible = true;
            //            button4.Visible = true;
            //#endif

            #region Settings

            foreach (Libs.Overwrite ow in (Libs.Overwrite[])Enum.GetValues(typeof(Libs.Overwrite)))
                Settings_OverwriteDropdown.Items.Add(ow);

            PopulateVideoCodecDropdown(Settings_VideoCodecDropdown);

            foreach (Libs.ACodec codec in (Libs.ACodec[])Enum.GetValues(typeof(Libs.ACodec)))
                Settings_AudioCodecDropdown.Items.Add(codec);

            foreach (Libs.Preset quality in (Libs.Preset[])Enum.GetValues(typeof(Libs.Preset)))
                Settings_QualityDropdown.Items.Add(quality);

            if (settings.loaded)
            {
                if (File.Exists(settings.ffmpegPath)) Settings_FFmpegPathBox.Text = settings.ffmpegPath;
                else if (File.Exists(Core.GetSubfolder(Core.SubFolders.Tools) + Core.GetTool(Core.Tools.ffmpeg)))
                {
                    settings.ffmpegPath = Core.GetSubfolder(Core.SubFolders.Tools) + Core.GetTool(Core.Tools.ffmpeg);
                    Settings_FFmpegPathBox.Text = Core.GetSubfolder(Core.SubFolders.Tools) + Core.GetTool(Core.Tools.ffmpeg);
                }

                if (File.Exists(settings.ffplayPath)) Settings_FFplayPathBox.Text = settings.ffplayPath;
                else if (File.Exists(Core.GetSubfolder(Core.SubFolders.Tools) + Core.GetTool(Core.Tools.ffplay)))
                {
                    settings.ffplayPath = Core.GetSubfolder(Core.SubFolders.Tools) + Core.GetTool(Core.Tools.ffplay);
                    Settings_FFplayPathBox.Text = Core.GetSubfolder(Core.SubFolders.Tools) + Core.GetTool(Core.Tools.ffplay);
                }

                if (Directory.Exists(settings.outputLocation)) Settings_DefaultOutputPathBox.Text = settings.outputLocation;
                else if (Directory.Exists(Core.GetSubfolder(Core.SubFolders.Output)))
                {
                    settings.outputLocation = Core.GetSubfolder(Core.SubFolders.Output);
                    Settings_DefaultOutputPathBox.Text = Core.GetSubfolder(Core.SubFolders.Output);
                }

                Settings_OverwriteDropdown.SelectedIndex = Settings_OverwriteDropdown.FindStringExact(settings.overwrite.ToString());
                Settings_VideoCodecDropdown.SelectedItem = settings.vCodec;
                Settings_AudioCodecDropdown.SelectedIndex = Settings_AudioCodecDropdown.FindStringExact(settings.aCodec.ToString());
                Settings_QualityDropdown.SelectedIndex = Settings_QualityDropdown.FindStringExact(settings.quality.ToString());

                Settings_HideConsoleCheckbox.Checked = settings.hideConsole;

                Settings_URIServerPort.Value = Convert.ToDecimal(settings.URIPort);
                if (settings.URIautoStart)
                {
                    Settings_URIServerAutoStart.Checked = settings.URIautoStart;
                    Settings_URIServerCheckbox.Checked = settings.URIautoStart;
                }

                if (hasInternet)
                {
                    Settings_InstalledVersionLabel.Text = settings.ffVersion;
                    Settings_LatestUpdateLabel.Text = settings.lastUpdate.ToString();

                    Update_InstalledVersionLabel.Text = settings.ffVersion;
                    Update_LatestUpdateLabel.Text = settings.lastUpdate.ToString();

                    Settings_OnlineVerLabel.Text = settings.nextUpdate;
                }
            }
            else //Default settings
            {
                if (!Directory.Exists(Core.GetSubfolder(Core.SubFolders.Output)))
                    Directory.Exists(Core.GetSubfolder(Core.SubFolders.Output));

                Settings_DefaultOutputPathBox.Text = Core.GetSubfolder(Core.SubFolders.Output);

                Settings_OverwriteDropdown.SelectedIndex = 0;
                Settings_VideoCodecDropdown.SelectedItem = Libs.VCodec.libx264;
                Settings_AudioCodecDropdown.SelectedIndex = 2;
                Settings_QualityDropdown.SelectedIndex = 0;
            }

            #endregion Settings

            #region Encoder

            //Get Settings Data
            foreach (Libs.Overwrite ow in (Libs.Overwrite[])Enum.GetValues(typeof(Libs.Overwrite)))
                Encoder_OverwriteBox.Items.Add(ow);

            PopulateVideoCodecDropdown(Encoder_VideoCodecBox);

            foreach (Libs.ACodec codec in (Libs.ACodec[])Enum.GetValues(typeof(Libs.ACodec)))
                Encoder_AudioCodecBox.Items.Add(codec);

            foreach (Libs.Preset quality in (Libs.Preset[])Enum.GetValues(typeof(Libs.Preset)))
                Encoder_PresetsBox.Items.Add(quality);

            //
            foreach (Libs.VideoFileExtensions ext in (Libs.VideoFileExtensions[])Enum.GetValues(typeof(Libs.VideoFileExtensions)))
                Encoder_ExtensionBox.Items.Add(ext);

            Encoder_ExtensionBox.Items.Add("---DIVIDER---");

            foreach (Libs.AudioFileExtensions ext in (Libs.AudioFileExtensions[])Enum.GetValues(typeof(Libs.AudioFileExtensions)))
                Encoder_ExtensionBox.Items.Add(ext);

            foreach (Libs.Tune tune in (Libs.Tune[])Enum.GetValues(typeof(Libs.Tune)))
                Encoder_TunerBox.Items.Add(tune);

            foreach (Libs.Size res in (Libs.Size[])Enum.GetValues(typeof(Libs.Size)))
                Encoder_ResolutionBox.Items.Add(res);

            foreach (Libs.Frames fps in (Libs.Frames[])Enum.GetValues(typeof(Libs.Frames)))
                Encoder_FPSBox.Items.Add(fps);

            if (settings.loaded)
            {
                Encoder_OverwriteBox.SelectedIndex = Encoder_OverwriteBox.FindStringExact(settings.overwrite.ToString());
                Encoder_VideoCodecBox.SelectedItem = settings.vCodec;
                Encoder_AudioCodecBox.SelectedIndex = Encoder_AudioCodecBox.FindStringExact(settings.aCodec.ToString());
                Encoder_PresetsBox.SelectedIndex = Encoder_PresetsBox.FindStringExact(settings.quality.ToString());
                Encoder_ExtensionBox.SelectedIndex = 0;
                Encoder_TunerBox.SelectedIndex = 0;
                Encoder_ResolutionBox.SelectedIndex = 0;
                Encoder_FPSBox.SelectedIndex = 0;
                Encoder_HideConsoleToggle.Checked = settings.hideConsole;

                if (Directory.Exists(settings.outputLocation))
                    Encoder_OutputFolderTextBox.Text = settings.outputLocation;
                else if (Directory.Exists(Core.GetSubfolder(Core.SubFolders.Output)))
                    Encoder_OutputFolderTextBox.Text = Core.GetSubfolder(Core.SubFolders.Output);
            }
            else //Default settings
            {
                Encoder_OverwriteBox.SelectedIndex = 0;
                Encoder_VideoCodecBox.SelectedItem = Libs.VCodec.libx264;
                Encoder_AudioCodecBox.SelectedIndex = 2;
                Encoder_PresetsBox.SelectedIndex = 0;
                Encoder_ExtensionBox.SelectedIndex = 0;
                Encoder_TunerBox.SelectedIndex = 0;
                Encoder_ResolutionBox.SelectedIndex = 0;
                Encoder_FPSBox.SelectedIndex = 0;
                Encoder_HideConsoleToggle.Checked = false;

                if (Directory.Exists(Core.GetSubfolder(Core.SubFolders.Output)))
                    Encoder_OutputFolderTextBox.Text = Core.GetSubfolder(Core.SubFolders.Output);
            }

            Encoder_VideoCodecBox.SelectedIndexChanged += Encoder_VideoCodecBox_SelectedIndexChanged;
            Encoder_VideoCodecBox_SelectedIndexChanged(Encoder_VideoCodecBox, EventArgs.Empty);

            #endregion Encoder

            #region Normalize Audio

            //Get Settings Data
            if (settings.loaded)
            {
                if (Directory.Exists(settings.outputLocation))
                    NormalizeAudio_OutputDirectory.Text = settings.outputLocation;
                else if (Directory.Exists(Core.GetSubfolder(Core.SubFolders.Output)))
                    NormalizeAudio_OutputDirectory.Text = Core.GetSubfolder(Core.SubFolders.Output);
            }
            else //Default settings
            {
                if (Directory.Exists(Core.GetSubfolder(Core.SubFolders.Output)))
                    NormalizeAudio_OutputDirectory.Text = Core.GetSubfolder(Core.SubFolders.Output);
            }

            #endregion Normalize Audio

            #region M3U8

            if (settings.loaded)
            {
                M3U8_HideConsoleCheckbox.Checked = settings.hideConsole;

                if (Directory.Exists(settings.outputLocation))
                    M3U8_OutputFolderTextbox.Text = settings.outputLocation;
                else if (Directory.Exists(Core.GetSubfolder(Core.SubFolders.Output)))
                    M3U8_OutputFolderTextbox.Text = Core.GetSubfolder(Core.SubFolders.Output);
            }
            else
            {
                if (Directory.Exists(Core.GetSubfolder(Core.SubFolders.Output)))
                    M3U8_OutputFolderTextbox.Text = Core.GetSubfolder(Core.SubFolders.Output);
            }

            // TODO: Add M3U8 settings to settings.cs
            M3U8_NumDownloadsAsync.Visible = false;

            #endregion M3U8

            #region Cut

            PopulateVideoCodecDropdown(Cut_VideoCodecBox);

            foreach (Libs.ACodec codec in (Libs.ACodec[])Enum.GetValues(typeof(Libs.ACodec)))
                Cut_AudioCodecBox.Items.Add(codec);

            foreach (Libs.Preset quality in (Libs.Preset[])Enum.GetValues(typeof(Libs.Preset)))
                Cut_PresetBox.Items.Add(quality);
            Cut_PresetBox.SelectedIndex = 0;

            for (int i = 0; i <= 51; i++) Cut_CRFBox.Items.Add(i.ToString());

            if (settings.loaded)
            {
                Cut_HideConsoleToggle.Checked = settings.hideConsole;
                Cut_VideoCodecBox.SelectedItem = settings.vCodec;
                Cut_AudioCodecBox.SelectedIndex = Cut_AudioCodecBox.FindStringExact(settings.aCodec.ToString());

                Cut_CRFBox.SelectedIndex = 0;

                if (Directory.Exists(settings.outputLocation))
                    Cut_OutputDirectoryBox.Text = settings.outputLocation;
                else if (Directory.Exists(Core.GetSubfolder(Core.SubFolders.Output)))
                    Cut_OutputDirectoryBox.Text = Core.GetSubfolder(Core.SubFolders.Output);
            }
            else
            {
                Cut_VideoCodecBox.SelectedItem = Libs.VCodec.libx265;
                Cut_AudioCodecBox.SelectedIndex = 2;

                Cut_CRFBox.SelectedIndex = 0;

                if (Directory.Exists(Core.GetSubfolder(Core.SubFolders.Output)))
                    Cut_OutputDirectoryBox.Text = Core.GetSubfolder(Core.SubFolders.Output);
            }

            #endregion Cut

            #region Merge

            if (settings.loaded)
            {
                Merge_HideConsoleToggle.Checked = settings.hideConsole;

                if (Directory.Exists(settings.outputLocation))
                    Merge_OutputDirectoryTextbox.Text = settings.outputLocation;
                else if (Directory.Exists(Core.GetSubfolder(Core.SubFolders.Output)))
                    Merge_OutputDirectoryTextbox.Text = Core.GetSubfolder(Core.SubFolders.Output);
            }
            else
            {
                if (Directory.Exists(Core.GetSubfolder(Core.SubFolders.Output)))
                    Merge_OutputDirectoryTextbox.Text = Core.GetSubfolder(Core.SubFolders.Output);
            }

            #endregion Merge

            //Set lower left information
            SoftwareLabel.Text = Core.softwareName + " " + Core.GetVersion();
            AuthorLabel.Text = Core.authorRealName + " AKA " + Core.authorName;
            GitLabel.Text = Core.softwareGIT;
        }

        private static void PopulateVideoCodecDropdown(ComboBox dropdown)
        {
            dropdown.Format += (sender, e) =>
            {
                if (e.ListItem is Libs.VCodec codec)
                {
                    string category;
                    if (codec == Libs.VCodec.Default || codec == Libs.VCodec.copy)
                        category = "Copy";
                    else if (Libs.IsAmdAmfEncoder(codec))
                        category = "GPU AMD";
                    else if (Libs.IsNvidiaNvencEncoder(codec))
                        category = "GPU NVIDIA";
                    else
                        category = "CPU";

                    string hint;
                    switch (codec)
                    {
                        case Libs.VCodec.libx264:
                        case Libs.VCodec.h264_amf:
                        case Libs.VCodec.h264_nvenc:
                            hint = " — widest playback support";
                            break;
                        case Libs.VCodec.libx265:
                        case Libs.VCodec.hevc_amf:
                        case Libs.VCodec.hevc_nvenc:
                            hint = " — smaller files";
                            break;
                        case Libs.VCodec.av1_amf:
                        case Libs.VCodec.av1_nvenc:
                            hint = " — best compression";
                            break;
                        default:
                            hint = "";
                            break;
                    }

                    e.Value = $"({category}) {codec}{hint}";
                }
            };

            foreach (Libs.VCodec codec in Enum.GetValues(typeof(Libs.VCodec)))
            {
                dropdown.Items.Add(codec);
                int labelWidth = TextRenderer.MeasureText(dropdown.GetItemText(codec), dropdown.Font).Width;
                dropdown.DropDownWidth = Math.Max(dropdown.DropDownWidth, labelWidth + SystemInformation.VerticalScrollBarWidth + 8);
            }
        }

        #region Tabs

        /// <summary>
        /// Add all tabs, in order, to be referenced.
        /// </summary>
        private void AddTabs()
        {
            //Set reference;
            Core.AddTab(Menu_EncoderTab, Menu_EncoderTabIndicator, Menu_EncoderTabLabel, EncoderMainPanel);
            Core.AddTab(Menu_CutMergeTab, Menu_CutMergeTabIndicator, Menu_CutMergeTabLabel, null);
            Core.AddTab(Menu_MergeTab, Menu_MergeTabIndicator, Menu_MergeTabLabel, MergeMainPanel);
            Core.AddTab(Menu_CutTab, Menu_CutTabIndicator, Menu_CutTabLabel, CutMainPanel);
            Core.AddTab(Menu_M3U8Tab, Menu_M3U8TabIndicator, Menu_M3U8TabLabel, M3U8MainPanel, hasInternet);
            Core.AddTab(Menu_ArgumentsTab, Menu_ArgumentsTabIndicator, Menu_ArgumentsTabLabel, ArgumentMainPanel);
            Core.AddTab(Menu_SettingsTab, Menu_SettingsTabIndicator, Menu_SettingsTabLabel, SettingsMainPanel);
            Core.AddTab(Menu_UpdatesTab, Menu_UpdatesTabIndicator, Menu_UpdatesTabLabel, UpdateMainPanel, hasInternet);
            Core.AddTab(Menu_NormalizeAudioTab, Menu_NormalizeAudioIndicator, Menu_NormalizeAudioLabel, NormalizeAudioMainPanel);
            Core.AddTab(Menu_StreamRecorderTab, Menu_StreamRecorderIndicator, Menu_StreamRecorderLabel, StreamRecorderMainPanel);
        }

        private void Menu_EncoderTabIndicator_Click(object sender, EventArgs e) => Core.ChangeTab(Core.Tabs.Encoder);

        private void Menu_CutMergeTabIndicator_Click(object sender, EventArgs e)
        {
            //notice.SetNotice("The Cut and Merge features is not yet fully implemented. Needs more testing.", NoticeModule.TypeNotice.Warning, true);
            Core.ChangeTab(Core.Tabs.CutMerge);
            Core.ChangeTab(Core.Tabs.Cut);
        }

        private void Menu_CutTabIndicator_Click(object sender, EventArgs e) => Core.ChangeTab(Core.Tabs.Cut);

        private void Menu_MergeTabIndicator_Click(object sender, EventArgs e) => Core.ChangeTab(Core.Tabs.Merge);

        private void Menu_M3U8TabIndicator_Click(object sender, EventArgs e) => Core.ChangeTab(Core.Tabs.M3U8);

        private void Menu_ArgumentsTabIndicator_Click(object sender, EventArgs e) => Core.ChangeTab(Core.Tabs.Argument);

        private void Menu_SettingsTabIndicator_Click(object sender, EventArgs e) => Core.ChangeTab(Core.Tabs.Settings);

        private void Menu_UpdatesTabIndicator_Click(object sender, EventArgs e) => Core.ChangeTab(Core.Tabs.Updater);

        #endregion Tabs

        #endregion Software Initialization

        #region Software Window

        /// <summary>
        /// Show information form.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void InfoIcon_Click(object sender, EventArgs e) => new SoftwareInformation().ShowDialog();

        /// <summary>
        /// Feature to show software when put in tray.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void TraySystem_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            Show();
            this.WindowState = FormWindowState.Normal;
            TraySystem.Visible = false;
        }

        /// <summary>
        /// Send software to tray.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void ToTrayButton_Click(object sender, EventArgs e)
        {
            Hide();
            TraySystem.Visible = true;

            TraySystem.ShowBalloonTip(1000);
        }

        /// <summary>
        /// Send user to GIT repo.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void GitLabel_Click(object sender, EventArgs e) => Process.Start(Core.softwareGITURL);

        /// <summary>
        /// Close notice message.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void NoticeCloseButton_Click(object sender, EventArgs e) => notice.CloseNotice();

        /// <summary>
        /// Close/Quit software.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void SoftwareCloseButton_Click(object sender, EventArgs e) => Application.Exit();

        /// <summary>
        /// Minimize the software.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void SoftwareMinimizeButton_Click(object sender, EventArgs e) => WindowState = FormWindowState.Minimized;

        /// <summary>
        ///Make software movable.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void TopLogo_MouseDown(object sender, MouseEventArgs e) => Core.MoveWindow(this, e);

        /// <summary>
        /// Runs when the software is about to close.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Main_FormClosing(object sender, FormClosingEventArgs e)
        {
            try
            {
                PlayProcess?.Kill();
            }
            catch (Win32Exception) { }
            catch (NotSupportedException) { }
            catch (InvalidOperationException) { }

            //Kill all modules and their respective threads.
            encodingProcessor?.KillThreads();
            // TODO: Fix possible crash...
            //m3u8Processor?.KillThreads();
            cutProcessor?.KillThreads();
            mergeProcessor?.KillThreads();
            uriRequestHandler?.KillServer();
            argumentsProcesser?.KillThreads();
            normalizeAudioProcesser?.KillThreads();
        }

        #endregion Software Window

        #region Testing

        // Buttons and text to show when pressing test buttons.
        private string _txt = "A notice system for errors, warnings, infos and successful operations.";

        private void Button1_Click(object sender, EventArgs e) => notice.SetNotice(_txt, NoticeModule.TypeNotice.Warning);

        private void Button2_Click(object sender, EventArgs e) => notice.SetNotice(_txt, NoticeModule.TypeNotice.Info);

        private void Button3_Click(object sender, EventArgs e) => notice.SetNotice(_txt, NoticeModule.TypeNotice.Error);

        private void Button4_Click(object sender, EventArgs e) => notice.SetNotice(_txt, NoticeModule.TypeNotice.Success);

        #endregion Testing

        #region Update Feature

        /// <summary>
        /// Check for updates.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Update_CheckForUpdateButton_Click(object sender, EventArgs e) => updater.StartUpdateCheckAsync(true);

        /// <summary>
        /// Updates ffmpeg.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Update_DownloadButton_Click(object sender, EventArgs e) => updater.StartUpdate();

        #endregion Update Feature

        #region Settings

        /// <summary>
        /// Open directory.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Settings_OpenDirectoryButton_Click(object sender, EventArgs e) => Core.OpenDirectory(Settings_DefaultOutputPathBox.Text);

        /// <summary>
        /// Sets the default output folder to the default subfolder.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Settings_AutoDefaultOutputButton_Click(object sender, EventArgs e)
        {
            if (!Directory.Exists(Core.GetSubfolder(Core.SubFolders.Output))) Directory.CreateDirectory(Core.GetSubfolder(Core.SubFolders.Output));

            settings.outputLocation = Core.GetSubfolder(Core.SubFolders.Output);
            Settings_DefaultOutputPathBox.Text = Core.GetSubfolder(Core.SubFolders.Output);
        }

        /// <summary>
        /// Sets data and saves settings to registry.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Settings_SaveButton_Click(object sender, EventArgs e)
        {
            settings.ffmpegPath = Settings_FFmpegPathBox.Text;
            settings.ffplayPath = Settings_FFplayPathBox.Text;
            if (Directory.Exists(Settings_DefaultOutputPathBox.Text)) settings.outputLocation = Settings_DefaultOutputPathBox.Text;

            settings.overwrite = (Libs.Overwrite)Enum.Parse(typeof(Libs.Overwrite), Settings_OverwriteDropdown.Text);
            settings.vCodec = (Libs.VCodec)Settings_VideoCodecDropdown.SelectedItem;
            settings.aCodec = (Libs.ACodec)Enum.Parse(typeof(Libs.ACodec), Settings_AudioCodecDropdown.Text);
            settings.quality = (Libs.Preset)Enum.Parse(typeof(Libs.Preset), Settings_QualityDropdown.Text);
            settings.hideConsole = Settings_HideConsoleCheckbox.Checked;

            settings.URIPort = Convert.ToInt32(Settings_URIServerPort.Value);
            settings.URIautoStart = Settings_URIServerAutoStart.Checked;

            settings.SaveSettings();
            notice.SetNotice("Settings have been saved successfully.", NoticeModule.TypeNotice.Success);
        }

        /// <summary>
        /// Resets settings and saves.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Settings_ResetButton_Click(object sender, EventArgs e)
        {
            Settings_FFmpegPathBox.Text = "";
            Settings_FFplayPathBox.Text = "";
            Settings_DefaultOutputPathBox.Text = "";

            Settings_OverwriteDropdown.SelectedIndex = 0;
            Settings_VideoCodecDropdown.SelectedItem = Libs.VCodec.libx264;
            Settings_AudioCodecDropdown.SelectedIndex = 2;
            Settings_QualityDropdown.SelectedIndex = 0;
            Settings_HideConsoleCheckbox.Checked = false;

            Settings_InstalledVersionLabel.Text = "";
            Settings_LatestUpdateLabel.Text = "";

            Settings_URIServerPort.Value = 288;
            Settings_URIServerAutoStart.Checked = false;

            settings.ResetSettings();
            settings.SaveSettings();

            Settings_DefaultOutputPathBox.Text = settings.outputLocation;
        }

        /// <summary>
        /// Change indicator status.
        /// </summary>
        /// <param name="status"></param>
        public void SetURIServerStatus(bool status)
        {
            if (status)
                Settings_URIServerIndicator.BackColor = Color.FromArgb(192, 255, 192);
            else
                Settings_URIServerIndicator.BackColor = Color.FromArgb(255, 128, 128);
        }

        /// <summary>
        /// Download Update and switch tab to Update utility.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Settings_DownloadButton_Click(object sender, EventArgs e)
        {
            updater.StartUpdate();
            Core.ChangeTab(Core.Tabs.Updater);
        }

        /// <summary>
        /// Set FFmpeg path.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Settings_FFMPEGLocationButton_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog op = new OpenFileDialog())
            {
                op.Filter = "Executable Files(*exe.exe)|ffmpeg.exe";

                DialogResult result = op.ShowDialog();
                if (result == DialogResult.OK) Settings_FFmpegPathBox.Text = op.FileName;
            }
        }

        /// <summary>
        /// Set FFplay path.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Settings_FFPLAYLocationButton_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog op = new OpenFileDialog())
            {
                op.Filter = "Executable Files(*exe.exe)|ffplay.exe";

                DialogResult result = op.ShowDialog();
                if (result == DialogResult.OK) Settings_FFplayPathBox.Text = op.FileName;
            }
        }

        /// <summary>
        /// Set default output path.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Settings_DefaultOutputButton_Click(object sender, EventArgs e)
        {
            using (FolderBrowserDialog fb = new FolderBrowserDialog())
            {
                DialogResult result = fb.ShowDialog();
                if (result == DialogResult.OK) Settings_DefaultOutputPathBox.Text = fb.SelectedPath;
            }
        }

        /// <summary>
        /// Start/Kill uriRequester feature.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Settings_URIServerCheckbox_CheckedChanged(object sender, EventArgs e)
        {
            if (Settings_URIServerCheckbox.Checked)
            {
                uriRequestHandler = new UriRequestsHandler(this, Convert.ToInt32(Settings_URIServerPort.Value));
                uriRequestHandler.StartServer();
            }
            else uriRequestHandler.StopServer();
        }

        #endregion Settings

        #region Encoder

        /// <summary>
        /// Open directory
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Encoder_OpenDirectoryButton_Click(object sender, EventArgs e) => Core.OpenDirectory(Encoder_OutputFolderTextBox.Text);

        /// <summary>
        /// Set default output directory.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Encoder_DefaultOutputButton_Click(object sender, EventArgs e)
        {
            if (!Directory.Exists(Core.GetSubfolder(Core.SubFolders.Output))) Directory.CreateDirectory(Core.GetSubfolder(Core.SubFolders.Output));
            Encoder_OutputFolderTextBox.Text = Core.GetSubfolder(Core.SubFolders.Output);
        }

        /// <summary>
        /// Play selected media.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Encoder_PlayButton_Click(object sender, EventArgs e)
        {
            if (!File.Exists(settings.ffplayPath))
            {
                notice.SetNotice("You need to specify the location of \"ffplay.exe\" to enable this function.", NoticeModule.TypeNotice.Error);
                return;
            }

            try
            {
                PlayProcess?.Kill();
            }
            catch (Win32Exception) { }
            catch (NotSupportedException) { }
            catch (InvalidOperationException) { }

            //check if there is a selected item in the listview.
            if (Encoder_FilesList.SelectedItems.Count > 0)
            {
                PlayProcess = new Process
                {
                    StartInfo =
                    {
                        FileName = settings.ffplayPath,
                        Arguments = " -ss 20 \"" + Encoder_FilesList.SelectedItems[0].Text + "\" -autoexit",
                        UseShellExecute = false
                    }
                };

                PlayProcess.Start();
            }
        }

        /// <summary>
        /// Set encoder output folder.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Encoder_OutputFolderButton_Click(object sender, EventArgs e)
        {
            using (FolderBrowserDialog fb = new FolderBrowserDialog())
            {
                DialogResult result = fb.ShowDialog();
                if (result == DialogResult.OK) Encoder_OutputFolderTextBox.Text = fb.SelectedPath;
            }
        }

        /// <summary>
        /// Handle dragged files onto listview.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Encoder_FilesList_DragDrop(object sender, DragEventArgs e)
        {
            if (encodingProcessor.encodingInProcess)
            {
                notice.SetNotice("The encoder is currently processing. Adding or removing elements from the list is not allowed while the process is active.", NoticeModule.TypeNotice.Error);
                return;
            }

            List<string> allowedExtensions = Libs.GetAllowedExtension();

            //Clear listview.
            Encoder_FilesList.Items.Clear();

            //Get all files dropped by user over the control.
            string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);

            //Detect if there was a directory. Use gather the files inside..
            if (Directory.Exists(files[0])) files = Directory.GetFiles(files[0]);

            //Add data to the listview.
            foreach (string file in files)
            {
                FileInfo f = new FileInfo(file);
                foreach (string ext in allowedExtensions)
                {
                    if ("." + ext == f.Extension.ToLower())
                    {
                        ListViewItem item = new ListViewItem(new[] { file, "• Waiting" });
                        Encoder_FilesList.Items.Add(item);
                        break;
                    }
                }
            }

            if (files.Length > Encoder_FilesList.Items.Count)
            {
                notice.SetNotice("Some files have been filtered out because their extensions are not allowed.", NoticeModule.TypeNotice.Warning);
            }
        }

        /// <summary>
        /// Change visually that drop is accepted
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Encoder_FilesList_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
        }

        /// <summary>
        /// Start encoding process.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Encoder_StartEncodingProcessButton_Click(object sender, EventArgs e)
        {
            //Stop if there are no files or application to work with.
            if (!File.Exists(settings.ffmpegPath))
            {
                notice.SetNotice("You need to specify the location of \"ffmpeg.exe\" to enable this function.", NoticeModule.TypeNotice.Error);
                return;
            }
            if (Encoder_FilesList.Items.Count < 1 || Encoder_FilesList.Items?[0].Text == "Drag and drop a folder or multiple files here...")
            {
                notice.SetNotice("The list of files to encode is empty. Drag a folder or files to the encoding table to add them.", NoticeModule.TypeNotice.Error);
                return;
            }

            //Create a queue to process.
            EncodeProcesserData processQueueData = new EncodeProcesserData(Encoder_OutputFolderTextBox.Text, Encoder_HideConsoleToggle.Checked);

            //For every file...
            for (int i = 0; i < Encoder_FilesList.Items.Count; i++)
            { 
                FileInfo file = new FileInfo(Encoder_FilesList.Items[i].Text);
                processQueueData.queue.Enqueue(CreateEncoderArgument(file));
            }

            //Start the encoding process.
            encodingProcessor.ProcessFileQueue(processQueueData);
        }

        private void Encoder_VideoCodecBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            bool isHardwareEncoder = Encoder_VideoCodecBox.SelectedItem is Libs.VCodec codec && Libs.IsHardwareEncoder(codec);
            if (isHardwareEncoder)
            {
                Encoder_TunerBox.SelectedItem = Libs.Tune.Default;
                Encoder_PresetsBox.SelectedItem = Libs.Preset.Default;
            }

            Encoder_TunerBox.Enabled = !isHardwareEncoder;
            Encoder_PresetsBox.Enabled = !isHardwareEncoder;
        }

        private void Encoder_ExtensionBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            string selected = Encoder_ExtensionBox.Text;

            if (selected == "---DIVIDER---")
            {
                Encoder_StartEncodingProcessButton.Enabled = false;
                return;
            }

            Libs.AudioFileExtensions parsed;
            bool isAudio = Enum.TryParse(selected, true, out parsed);
            Encoder_VideoCodecBox.Enabled = !isAudio;
            Encoder_StartEncodingProcessButton.Enabled = true;
        }

        #endregion Encoder

        #region M3U8

        /// <summary>
        /// Open directory.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void M3U8_OpenDirectoryButton_Click(object sender, EventArgs e) => Core.OpenDirectory(M3U8_OutputFolderTextbox.Text);

        /// <summary>
        /// Set default output folder.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void M3U8_DefaultOutputButton_Click(object sender, EventArgs e)
        {
            if (!Directory.Exists(Core.GetSubfolder(Core.SubFolders.Output))) Directory.CreateDirectory(Core.GetSubfolder(Core.SubFolders.Output));
            M3U8_OutputFolderTextbox.Text = Core.GetSubfolder(Core.SubFolders.Output);
        }

        /// <summary>
        /// Remove M3U8 list item.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void HLS_RemoveHLSButton_Click(object sender, EventArgs e)
        {
            if (m3u8Processor.inProcess)
            {
                notice.SetNotice("M3U8 is currently processing. You cannot add or remove items from the list while the process is active.", NoticeModule.TypeNotice.Error);
                return;
            }

            RemoveSelectedRows(M3U8_listView);
        }

        /// <summary>
        /// Preview M3U8 stream.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void HLS_PlayButton_Click(object sender, EventArgs e)
        {
            if (M3U8_listView.SelectedItems.Count == 0)
                return;

            try
            {
                var item = M3U8_listView.SelectedItems[0];
                var source = item.Tag as M3U8Argument;
                if (!StartMediaPreview(item.SubItems[1].Text, source?.program, source?.referer, source?.userAgent, source?.requestHeaders))
                    notice.SetNotice("Set the path to ffplay.exe in Settings.", NoticeModule.TypeNotice.Error);
            }
            catch (Win32Exception ex) { notice.SetNotice(ex.Message, NoticeModule.TypeNotice.Error); }
            catch (InvalidOperationException ex) { notice.SetNotice(ex.Message, NoticeModule.TypeNotice.Error); }
        }

        internal bool StartMediaPreview(string url, int? program = null, string referer = null, string userAgent = null,
            string requestHeaders = null)
        {
            if (!File.Exists(settings.ffplayPath))
                return false;

            try
            {
                PlayProcess?.Kill();
            }
            catch (Win32Exception) { }
            catch (NotSupportedException) { }
            catch (InvalidOperationException) { }

            PlayProcess?.Dispose();
            PlayProcess = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = settings.ffplayPath,
                    Arguments = BuildMediaPreviewArguments(url, program, referer, userAgent, requestHeaders),
                    UseShellExecute = false
                }
            };
            if (!string.IsNullOrEmpty(requestHeaders))
                PlayProcess.StartInfo.EnvironmentVariables.Remove("FFREPORT");
            return PlayProcess.Start();
        }

        internal static string BuildMediaPreviewArguments(string url, int? program, string referer, string userAgent,
            string requestHeaders = null)
        {
            string selection = program.HasValue ? $" -vst p:{program.Value}:v:0 -ast p:{program.Value}:a:0" : "";
            return $"-hide_banner -loglevel error -autoexit{selection}{M3U8Argument.HttpInputOptions(referer, userAgent, requestHeaders)} -i \"{url}\"";
        }

        /// <summary>
        /// Set Default output folder.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void M3U8_OutputButton_Click(object sender, EventArgs e)
        {
            using (FolderBrowserDialog fb = new FolderBrowserDialog())
            {
                DialogResult result = fb.ShowDialog();
                if (result == DialogResult.OK) M3U8_OutputFolderTextbox.Text = fb.SelectedPath;
            }
        }

        /// <summary>
        /// Show and add M3U8 form.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void M3U8_AddM3U8Button_Click(object sender, EventArgs e)
        {
            if (m3u8Processor.inProcess)
            {
                notice.SetNotice("M3U8 is already processing. You cannot add or remove elements of the list while the process is active.", NoticeModule.TypeNotice.Error);
                return;
            }

            using (AddM3U8URL form = new AddM3U8URL())
            {
                DialogResult res = form.ShowDialog();
                if (res == DialogResult.OK)
                {
                    AddM3U8URLData(form.NameField.Text, form.URLField.Text);
                }
            }
        }

        /// <summary>
        /// Parse and add M3U8 item.
        /// </summary>
        /// <param name="customName"></param>
        /// <param name="url"></param>
        private void AddM3U8URLData(string customName, string url)
        {
            string name;
            if (customName == "" || customName == "Name...") name = Path.GetFileNameWithoutExtension(new Uri(url).LocalPath);
            else name = customName;

            ListViewItem item = new ListViewItem(new[] { name, url, "• Waiting" });
            M3U8_listView.Items.Add(item);
        }

        /// <summary>
        /// Start M3U8 download
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private async void M3U8_StartButton_Click(object sender, EventArgs e)
        {
            //Stop if there are no files or application to work with.
            if (!File.Exists(settings.ffmpegPath))
            {
                notice.SetNotice("You need to specify the location of \"ffmpeg.exe\" to enable this function.", NoticeModule.TypeNotice.Error);
                return;
            }
            if (M3U8_listView.Items.Count < 1)
            {
                notice.SetNotice("The list of files to encode is empty. Aborting process.", NoticeModule.TypeNotice.Error);
                return;
            }

            //Create a queue to process.
            M3U8ProcesserData processQueueData = new M3U8ProcesserData(M3U8_OutputFolderTextbox.Text, M3U8_HideConsoleCheckbox.Checked);

            //For every file...
            foreach (ListViewItem item in M3U8_listView.Items)
                processQueueData.Add(item.SubItems[0].Text, item.SubItems[1].Text, item.Tag as M3U8Argument);


            //Start the encoding process.
            await m3u8Processor.ProcessFileQueue(processQueueData, M3U8_MultiDownload_CheckBox.Checked, Int32.Parse(M3U8_NumDownloadsAsync.Value.ToString()));
        }

        #endregion M3U8

        #region Cut

        /// <summary>
        /// Open directory.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Cut_OpenDirectoryButton_Click(object sender, EventArgs e) => Core.OpenDirectory(Cut_OutputDirectoryBox.Text);

        /// <summary>
        /// Set Default output folder.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Cut_DefaultOutputButton_Click(object sender, EventArgs e)
        {
            if (!Directory.Exists(Core.GetSubfolder(Core.SubFolders.Output))) Directory.CreateDirectory(Core.GetSubfolder(Core.SubFolders.Output));
            Cut_OutputDirectoryBox.Text = Core.GetSubfolder(Core.SubFolders.Output);
        }

        /// <summary>
        /// Set input media
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Cut_InputMediaButton_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog op = new OpenFileDialog())
            {
                // TODO: Add real filters to everything?

                DialogResult result = op.ShowDialog();
                if (result == DialogResult.OK) Cut_MediaInputTextbox.Text = op.FileName;
            }
        }

        /// <summary>
        /// Convert input to strings
        /// </summary>
        /// <returns></returns>
        private TimeSpan GetCutStart() => new TimeSpan(0, (int)Cut_StartHours.Value,
            (int)Cut_StartMinutes.Value, (int)Cut_StartSeconds.Value, (int)Cut_StartMiliseconds.Value);

        private TimeSpan GetCutEnd() => new TimeSpan(0, (int)Cut_EndHours.Value,
            (int)Cut_EndMinutes.Value, (int)Cut_EndSeconds.Value, (int)Cut_EndMiliseconds.Value);

        private static string FormatCutRange(TimeSpan start, TimeSpan end) =>
            $"{TimeStamps.Format(start)} - {TimeStamps.Format(end)}";

        /// <summary>
        /// Add timespans if they don't already exist.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Cut_AddTimespanButton_Click(object sender, EventArgs e)
        {
            if (cutProcessor.inProcess)
            {
                notice.SetNotice("Cutting is already in progress. You cannot add or remove items from the list while the process is active.", NoticeModule.TypeNotice.Error);
                return;
            }

            TimeSpan start = GetCutStart();
            TimeSpan end = GetCutEnd();
            if (end <= start)
            {
                notice.SetNotice("The end timestamp must be after the start timestamp.", NoticeModule.TypeNotice.Warning);
                return;
            }

            string timespan = FormatCutRange(start, end);
            if (Cut_listView.FindItemWithText(timespan) == null)
                Cut_listView.Items.Add(new ListViewItem(timespan) { Tag = new TimeStamps(start, end, 0) });
        }

        /// <summary>
        /// On value Change on Cut timers
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Cut_StartHours_ValueChanged(object sender, EventArgs e)
        {
            TimeSpan start = GetCutStart();
            TimeSpan end = GetCutEnd();
            Cut_PreviewLabel.ForeColor = end <= start ? Color.FromArgb(255, 128, 128) : Color.Black;
            Cut_PreviewLabel.Text = FormatCutRange(start, end);
        }

        /// <summary>
        /// Remove timespan
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Cut_RemoveSelectedButton_Click(object sender, EventArgs e)
        {
            if (cutProcessor.inProcess)
            {
                notice.SetNotice("Cutting is already in progress. You cannot add or remove items from the list while the process is active.", NoticeModule.TypeNotice.Error);
                return;
            }

            RemoveSelectedRows(Cut_listView);
        }

        /// <summary>
        /// Start cutting media
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Cut_StartCuttingButton_Click(object sender, EventArgs e)
        {
            //Stop if there are no files or application to work with.
            if (!File.Exists(settings.ffmpegPath))
            {
                notice.SetNotice("You need to specify a location of \"ffmpeg.exe\" to use this function.", NoticeModule.TypeNotice.Error);
                return;
            }
            if (!File.Exists(Cut_MediaInputTextbox.Text))
            {
                notice.SetNotice("You have selected an input media that appears to be missing. Please try again.", NoticeModule.TypeNotice.Error);
                return;
            }
            if (Cut_listView.Items.Count < 1)
            {
                notice.SetNotice("The list of timestamps to cut/encode is empty. Please add timestamp(s).", NoticeModule.TypeNotice.Warning);
                return;
            }

            //Create a queue to process.
            Queue<TimeStamps> queue = new Queue<TimeStamps>();

            //For every file...
            foreach (ListViewItem item in Cut_listView.Items)
            {
                var range = (TimeStamps)item.Tag;
                queue.Enqueue(new TimeStamps(range.Start, range.End, queue.Count + 1));
            }

            CutArgument processQueueData = new CutArgument(new FileInfo(Cut_MediaInputTextbox.Text), Cut_OutputDirectoryBox.Text, queue, (Libs.VCodec)Cut_VideoCodecBox.SelectedItem, (Libs.ACodec)Enum.Parse(typeof(Libs.ACodec), Cut_AudioCodecBox.Text, true), Cut_CRFBox.Text, (Libs.Preset)Enum.Parse(typeof(Libs.Preset), Cut_PresetBox.Text, true));

            //Start the encoding process.
            cutProcessor.ProcessFileQueue(processQueueData);
        }

        #endregion Cut

        #region Merge

        /// <summary>
        /// Open directory.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Merge_OpenDirectoryButton_Click(object sender, EventArgs e) => Core.OpenDirectory(Merge_OutputDirectoryTextbox.Text);

        /// <summary>
        /// Set default output folder.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Merge_DefaultOutputButton_Click(object sender, EventArgs e)
        {
            if (!Directory.Exists(Core.GetSubfolder(Core.SubFolders.Output))) Directory.CreateDirectory(Core.GetSubfolder(Core.SubFolders.Output));
            Merge_OutputDirectoryTextbox.Text = Core.GetSubfolder(Core.SubFolders.Output);
        }

        /// <summary>
        /// Handle dragged files onto listview.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Merge_listView_DragDrop(object sender, DragEventArgs e)
        {
            if (mergeProcessor.inProcess)
            {
                notice.SetNotice("Merging is already in progress. You cannot add or remove items from the list while the process is active.", NoticeModule.TypeNotice.Error);
                return;
            }

            List<string> allowedExtensions = Libs.GetAllowedExtension();

            //Clear listview.
            Merge_listView.Items.Clear();

            //Get all files dropped by user over the control.
            string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);

            //Detect if there was a directory. Use only directory.
            if (Directory.Exists(files[0])) files = Directory.GetFiles(files[0]);

            //Add data to the listview.
            foreach (string file in files)
            {
                FileInfo f = new FileInfo(file);
                foreach (string ext in allowedExtensions)
                {
                    if ("." + ext == f.Extension.ToLower())
                    {
                        ListViewItem item = new ListViewItem(new[] { (Merge_listView.Items.Count + 1).ToString(), file });
                        Merge_listView.Items.Add(item);
                        break;
                    }
                }
            }

            if (files.Length > Merge_listView.Items.Count)
            {
                notice.SetNotice("Some files has been filtered out since they were not an allowed extension.", NoticeModule.TypeNotice.Warning);
            }
        }

        /// <summary>
        /// Change visually that drop is accepted.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Merge_listView_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
        }

        /// <summary>
        /// Start merging files.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Merge_StartButton_Click(object sender, EventArgs e)
        {
            if (Merge_listView.Items.Count == 0 ||
                Merge_listView.Items[0].SubItems[1].Text == "Drag and drop a folder or multiple files here to add them for processing.")
            {
                notice.SetNotice("The file list cannot be empty. Drag files onto the list.", NoticeModule.TypeNotice.Error);
                return;
            }

            var data = new List<string>();
            foreach (ListViewItem item in Merge_listView.Items)
                data.Add(item.SubItems[1].Text);

            if (Core.WriteConcatFile(data, "tmptest.txt") && Directory.Exists(Merge_OutputDirectoryTextbox.Text) && Core.IsValidFilename(Merge_OutputFileName.Text))
            {
                MergeProcesserData processData = new MergeProcesserData(Core.GetSubfolder(Core.SubFolders.tmp) + "tmptest.txt", Merge_OutputDirectoryTextbox.Text, Merge_OutputFileName.Text, Path.GetExtension(Merge_listView.Items[0].SubItems[1].Text), Merge_HideConsoleToggle.Checked);
                mergeProcessor.ProcessMerge(processData);
            }
        }

        /// <summary>
        /// Show data from selected media.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Merge_listView_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (Merge_listView.SelectedItems.Count > 0 && Merge_listView.SelectedItems[0].SubItems[1].Text != "Drag & drop here...")
            {
                FileInfo file = new FileInfo(Merge_listView.SelectedItems[0].SubItems[1].Text);
                Merge_mediaOrderLabel.Text = Merge_listView.SelectedItems[0].SubItems[0].Text;
                Merge_mediaPathLabel.Text = file.FullName;
                toolTip.SetToolTip(Merge_mediaPathLabel, file.FullName);
                if (file.Exists)
                    Merge_SizeLabel.Text = Core.WordNotation(file.Length).Replace("/s", "");
                else
                    Merge_SizeLabel.Text = "File moved or deleted.";
                Merge_mediaExtensionLabel.Text = file.Extension;
                List<string> knownExtensions = CommonExtensions.GetAllExtensionsList();
                int known = -1;
                for (int i = 0; i < knownExtensions.Count; i++)
                {
                    if (knownExtensions[i] == file.Extension)
                    {
                        known = i;
                        break;
                    }
                }
                if (known > -1)
                {
                    List<string> desc = CommonExtensions.GetAllExtensionsDescriptionsList();
                    Merge_mediaExtensionDescLabel.Text = desc[known];
                }
            }
            else
            {
                Merge_mediaOrderLabel.Text = "";
                Merge_mediaPathLabel.Text = "";
                toolTip.SetToolTip(Merge_mediaPathLabel, "");
                Merge_SizeLabel.Text = "";
                Merge_mediaExtensionLabel.Text = "";
                Merge_mediaExtensionDescLabel.Text = "";
            }
        }

        #endregion Merge

        #region Argument

        /// <summary>
        /// Builds the encode string
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Argument_ShowEncodeButton_Click(object sender, EventArgs e)
        {
            ShowEncoderArguments(false);
        }

        private void Encoder_ViewCommandButton_Click(object sender, EventArgs e) => ShowEncoderArguments(true);

        private void ShowEncoderArguments(bool fromEncoder)
        {
            var selected = Encoder_FilesList.SelectedItems.Count > 0 ? Encoder_FilesList.SelectedItems[0] : null;
            string path = selected?.Text;
            bool hasFile = Path.IsPathRooted(path);
            if (fromEncoder && !hasFile)
            {
                notice.SetNotice("Select a file in the Encoder list to view its command.", NoticeModule.TypeNotice.Info);
                return;
            }

            string arguments = selected?.Tag as string;
            if (arguments == null)
            {
                if (!Encoder_StartEncodingProcessButton.Enabled)
                {
                    notice.SetNotice("Select an output format in the Encoder first.", NoticeModule.TypeNotice.Warning);
                    return;
                }

                arguments = CreateEncoderArgument(hasFile ? new FileInfo(path) : null).BuildProcessArguments();
            }

            Argument_PreviewBox.Text = arguments;
            if (fromEncoder)
                Core.ChangeTab(Core.Tabs.Argument);
        }

        private EncoderArgument CreateEncoderArgument(FileInfo inputFile)
        {
            return new EncoderArgument(
                (Libs.Overwrite)Encoder_OverwriteBox.SelectedItem,
                inputFile,
                (Libs.VCodec)Encoder_VideoCodecBox.SelectedItem,
                (Libs.ACodec)Encoder_AudioCodecBox.SelectedItem,
                (Libs.Tune)Encoder_TunerBox.SelectedItem,
                (Libs.Preset)Encoder_PresetsBox.SelectedItem,
                (Libs.Frames)Encoder_FPSBox.SelectedItem,
                (Libs.Size)Encoder_ResolutionBox.SelectedItem,
                Encoder_OutputFolderTextBox.Text,
                inputFile == null ? "filename" : Path.GetFileNameWithoutExtension(inputFile.Name),
                Encoder_ExtensionBox.Text);
        }

        /// <summary>
        /// Builds the cut string
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Argument_ShowCutButton_Click(object sender, EventArgs e)
        {
            Queue<TimeStamps> queue = new Queue<TimeStamps>();
            queue.Enqueue(new TimeStamps(TimeSpan.Zero, TimeSpan.FromSeconds(30), 0));

            CutArgument args = new CutArgument(null, Core.GetSubfolder(Core.SubFolders.Output) + "output.mp4", queue, (Libs.VCodec)Cut_VideoCodecBox.SelectedItem, (Libs.ACodec)Enum.Parse(typeof(Libs.ACodec), Cut_AudioCodecBox.Text, true), Cut_CRFBox.Text, (Libs.Preset)Enum.Parse(typeof(Libs.Preset), Cut_PresetBox.Text, true));

            Argument_PreviewBox.Text = args.ExecuteArgs();
        }

        /// <summary>
        /// Builds the M3U8 string
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Argument_ShowM3U8Button_Click(object sender, EventArgs e) => Argument_PreviewBox.Text = $"-y -i \"http://whateverurl.com/stuff.m3u8\" -c copy \"{Core.GetSubfolder(Core.SubFolders.Output)}outputfile.mp4\"";

        /// <summary>
        /// Builds the Merge string
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Argument_ShowMergeButton_Click(object sender, EventArgs e) => Argument_PreviewBox.Text = $"-y -f concat -safe 0 -i \"C:\\filelist.txt\" \"{Core.GetSubfolder(Core.SubFolders.Output)}OutputFileName.extension\"";

        /// <summary>
        /// Run custom argument
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Argument_RunArgumentButton_Click(object sender, EventArgs e) => argumentsProcesser.ProcessArgs(Argument_PreviewBox.Text);

        private void Argument_CopyCommandButton_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(Argument_PreviewBox.Text))
                return;

            try
            {
                Clipboard.SetText(Argument_PreviewBox.Text);
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                notice.SetNotice("Could not copy the command. The clipboard may be in use.", NoticeModule.TypeNotice.Warning);
            }
        }

        /// <summary>
        /// Clear argument box
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Argument_ClearButton_Click(object sender, EventArgs e) => Argument_PreviewBox.Text = "";

        private void Argument_ShowRecordStreamTimerButton_Click(object sender, EventArgs e) => Argument_PreviewBox.Text = $"-y -i \"URL_to.m3u8\" -c copy -t 00:59:00 \"{Core.GetSubfolder(Core.SubFolders.Output)}local file.mp4\"";

        #endregion Argument

        private void M3U8_listView_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            if (m3u8Processor.inProcess)
            {
                notice.SetNotice("M3U8 is already processing. You cannot add/remove or edit elements of the list while the process is active.", NoticeModule.TypeNotice.Error);
                return;
            }

            ListViewHitTestInfo hitTest = M3U8_listView.HitTest(e.Location);
            if (hitTest.Item != null) // replace "item name" with the name of the item you want to handle
            {
                using (AddM3U8URL form = new AddM3U8URL(true, hitTest.Item.SubItems[0].Text, hitTest.Item.SubItems[1].Text))
                {
                    DialogResult res = form.ShowDialog();
                    if (res == DialogResult.OK)
                    {
                        hitTest.Item.SubItems[0].Text = form.NameField.Text;
                        hitTest.Item.SubItems[1].Text = form.URLField.Text;
                    }
                }
            }
        }

        private void M3U8_button_clear_Click(object sender, EventArgs e)
        {
            if (m3u8Processor.inProcess)
            {
                notice.SetNotice("M3U8 is already processing. You cannot add or remove elements of the list while the process is active.", NoticeModule.TypeNotice.Error);
                return;
            }

            M3U8_listView.Items.Clear();
        }

        private void MediaList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyData != Keys.Delete || !(sender is ListView list) || list.SelectedItems.Count == 0)
                return;

            e.SuppressKeyPress = true;
            if (list == M3U8_listView)
            {
                HLS_RemoveHLSButton_Click(sender, e);
                return;
            }
            if (list == Cut_listView)
            {
                Cut_RemoveSelectedButton_Click(sender, e);
                return;
            }

            bool busy = (list == Encoder_FilesList && encodingProcessor.encodingInProcess) ||
                (list == NormalizeAudio_ListView && normalizeAudioProcesser.normalizeAudioInProcess) ||
                (list == Merge_listView && mergeProcessor.inProcess);
            if (busy) return;

            RemoveSelectedRows(list);
            if (list == Merge_listView) RenumberItems();
        }

        private static void RemoveSelectedRows(ListView list)
        {
            for (int i = list.SelectedItems.Count - 1; i >= 0; i--)
                list.Items.Remove(list.SelectedItems[i]);
        }

        private void Cut_MediaInputTextbox_DragDrop(object sender, DragEventArgs e)
        {

            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);

                if (files.Length == 1) // Ensure only one file is dropped
                {
                    string file = files[0];

                    if (File.Exists(file)) // Ensure it's a file, not a folder
                    {
                        List<string> allowedExtensions = Libs.GetAllowedExtension();
                        string extension = Path.GetExtension(file).TrimStart('.').ToLower();

                        if (allowedExtensions.Contains(extension))
                        {
                            Cut_MediaInputTextbox.Text = file;
                        }
                        else
                        {
                            notice.SetNotice("The selected file has an unsupported extension. Please choose a file with a valid extension.", NoticeModule.TypeNotice.Warning);
                        }
                    }
                    else
                    {
                        notice.SetNotice("The selected file does not exist. Please verify the file path and try again.", NoticeModule.TypeNotice.Warning);
                    }
                }
                else
                {
                    notice.SetNotice("Only one file can be dropped at a time. Please try again.", NoticeModule.TypeNotice.Warning);
                }
            }
            else
            {
                notice.SetNotice("No file detected. Please drag and drop a file.", NoticeModule.TypeNotice.Warning);
            }
        }

        private void Cut_MediaInputTextbox_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
        }

        private void Merge_MoveItemUp_Button_Click(object sender, EventArgs e)
        {
            if (Merge_listView.SelectedItems.Count == 0) return; // No item selected
            int index = Merge_listView.SelectedItems[0].Index;

            if (index > 0) // Ensure it's not the first item
            {
                SwapItems(index, index - 1);
                RenumberItems();
            }
        }

        private void Merge_MoveItemDown_Button_Click(object sender, EventArgs e)
        {
            if (Merge_listView.SelectedItems.Count == 0) return; // No item selected
            int index = Merge_listView.SelectedItems[0].Index;

            if (index < Merge_listView.Items.Count - 1) // Ensure it's not the last item
            {
                SwapItems(index, index + 1);
                RenumberItems();
            }
        }

        private void SwapItems(int index1, int index2)
        {
            ListViewItem item1 = Merge_listView.Items[index1];
            ListViewItem item2 = Merge_listView.Items[index2];

            // Swap text values directly instead of removing items
            for (int i = 0; i < item1.SubItems.Count; i++)
            {
                string temp = item1.SubItems[i].Text;
                item1.SubItems[i].Text = item2.SubItems[i].Text;
                item2.SubItems[i].Text = temp;
            }

            // Keep the moved item selected
            item2.Selected = true;
            item2.Focused = true;
            Merge_listView.Focus();
        }

        private void RenumberItems()
        {
            for (int i = 0; i < Merge_listView.Items.Count; i++)
            {
                Merge_listView.Items[i].SubItems[0].Text = (i + 1).ToString(); // Update numbering
            }
        }

        private void M3U8_MultiDownload_CheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if (M3U8_MultiDownload_CheckBox.Checked)
            {
                M3U8_NumDownloadsAsync.Visible = true;
            }
            else
            {
                M3U8_NumDownloadsAsync.Visible = false;
            }
        }

        private void Menu_NormalizeAudioIndicator_Click(object sender, EventArgs e)
        {
            Core.ChangeTab(Core.Tabs.NormalizeAudio);
        }

        private void NormalizeAudio_ListView_DragDrop(object sender, DragEventArgs e)
        {
            if (normalizeAudioProcesser.normalizeAudioInProcess)
            {
                notice.SetNotice("The Normalizer is currently processing. Adding or removing elements from the list is not allowed while the process is active.", NoticeModule.TypeNotice.Error);
                return;
            }

            //Clear listview.
            NormalizeAudio_ListView.Items.Clear();

            //Get all files dropped by user over the control.
            string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);

            //Detect if there was a directory. Use gather the files inside..
            if (files == null || files.Length == 0) return;
            if (Directory.Exists(files[0])) files = Directory.GetFiles(files[0]);

            //Add data to the listview.
            foreach (string file in files)
            {
                FileInfo f = new FileInfo(file);
                if (NormalizeAudioProcesser.SupportsExtension(f.Extension))
                {
                    NormalizeAudio_ListView.Items.Add(new ListViewItem(new[] { file, "• Waiting" }));
                }
            }

            if (files.Length > NormalizeAudio_ListView.Items.Count)
            {
                notice.SetNotice("Some files have been filtered out because their extensions are not allowed.", NoticeModule.TypeNotice.Warning);
            }
        }

        private void NormalizeAudio_ListView_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
        }

        private void NormalizeAudio_SetOutputButton_Click(object sender, EventArgs e)
        {
            using (FolderBrowserDialog fb = new FolderBrowserDialog())
            {
                DialogResult result = fb.ShowDialog();
                if (result == DialogResult.OK) NormalizeAudio_OutputDirectory.Text = fb.SelectedPath;
            }
        }

        private void NormalizeAudio_ResetDefaultButton_Click(object sender, EventArgs e)
        {
            if (!Directory.Exists(Core.GetSubfolder(Core.SubFolders.Output))) Directory.CreateDirectory(Core.GetSubfolder(Core.SubFolders.Output));
            NormalizeAudio_OutputDirectory.Text = Core.GetSubfolder(Core.SubFolders.Output);
        }

        private void NormalizeAudio_OpenOutputDirectory_Click(object sender, EventArgs e) => Core.OpenDirectory(NormalizeAudio_OutputDirectory.Text);

        private void NormalizeAudio_StartNormalizingAudioButton_Click(object sender, EventArgs e)
        {
            if (normalizeAudioProcesser.normalizeAudioInProcess)
            {
                normalizeAudioProcesser.KillThreads();
                return;
            }

            //Stop if there are no files or application to work with.
            if (!File.Exists(settings.ffmpegPath))
            {
                notice.SetNotice("You need to specify the location of \"ffmpeg.exe\" to enable this function.", NoticeModule.TypeNotice.Error);
                return;
            }
            if (NormalizeAudio_ListView.Items.Count < 1 || NormalizeAudio_ListView.Items?[0].Text == "Drag and drop a folder or multiple files here...")
            {
                notice.SetNotice("The list of files to normalize is empty. Drag a folder or files to the normalize table to add them.", NoticeModule.TypeNotice.Error);
                return;
            }

            //Create a queue to process.
            NormalizeAudioData processQueueData = new NormalizeAudioData(NormalizeAudio_OutputDirectory.Text,
                NormalizeAudio_HideConsoleCheckbox.Checked, NormalizeAudio_Target.Value,
                NormalizeAudio_TwoPass.Checked, NormalizeAudio_ExportFlac.Checked);

            //For every file...
            for (int i = 0; i < NormalizeAudio_ListView.Items.Count; i++)
            {
                processQueueData.Add(NormalizeAudio_ListView.Items[i].Text);
            }

            //Start the encoding process.
            normalizeAudioProcesser.ProcessFileQueue(processQueueData);
        }

        private void Menu_StreamRecorderIndicator_Click(object sender, EventArgs e)
        {
            Core.ChangeTab(Core.Tabs.RecordStream);
        }

    }
}
