param([switch]$ProbeAudio)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Xaml, System.Windows.Forms

$audioInterop = @'
using System;
using System.Runtime.InteropServices;

namespace SoundDesk {
  [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
  internal class MMDeviceEnumeratorComObject { }

  internal enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
  internal enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

  [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  internal interface IMMDeviceEnumerator {
    void EnumAudioEndpoints(EDataFlow dataFlow, uint stateMask, out object devices);
    void GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice endpoint);
    void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice endpoint);
    void RegisterEndpointNotificationCallback(IntPtr client);
    void UnregisterEndpointNotificationCallback(IntPtr client);
  }

  [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  internal interface IMMDevice {
    void Activate(ref Guid iid, uint clsctx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
    void OpenPropertyStore(uint access, out IntPtr properties);
    void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    void GetState(out uint state);
  }

  [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  public interface IAudioEndpointVolume {
    void RegisterControlChangeNotify(IntPtr client);
    void UnregisterControlChangeNotify(IntPtr client);
    void GetChannelCount(out uint channelCount);
    void SetMasterVolumeLevel(float level, ref Guid eventContext);
    void SetMasterVolumeLevelScalar(float level, ref Guid eventContext);
    void GetMasterVolumeLevel(out float level);
    void GetMasterVolumeLevelScalar(out float level);
    void SetChannelVolumeLevel(uint channel, float level, ref Guid eventContext);
    void SetChannelVolumeLevelScalar(uint channel, float level, ref Guid eventContext);
    void GetChannelVolumeLevel(uint channel, out float level);
    void GetChannelVolumeLevelScalar(uint channel, out float level);
    void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid eventContext);
    void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    void GetVolumeStepInfo(out uint step, out uint stepCount);
    void VolumeStepUp(ref Guid eventContext);
    void VolumeStepDown(ref Guid eventContext);
    void QueryHardwareSupport(out uint supportMask);
    void GetVolumeRange(out float minDb, out float maxDb, out float incrementDb);
  }

  public static class CoreAudio {
    private static IAudioEndpointVolume GetDefaultPlaybackVolume() {
      IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
      IMMDevice device;
      enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out device);
      Guid iid = typeof(IAudioEndpointVolume).GUID;
      object instance;
      device.Activate(ref iid, 23, IntPtr.Zero, out instance);
      return (IAudioEndpointVolume)instance;
    }
    public static uint GetChannelCount() {
      uint count;
      GetDefaultPlaybackVolume().GetChannelCount(out count);
      return count;
    }
    public static float GetMasterVolume() {
      float value;
      GetDefaultPlaybackVolume().GetMasterVolumeLevelScalar(out value);
      return value;
    }
    public static bool GetMute() {
      bool value;
      GetDefaultPlaybackVolume().GetMute(out value);
      return value;
    }
    public static void SetMasterVolume(float value) {
      Guid context = Guid.Empty;
      GetDefaultPlaybackVolume().SetMasterVolumeLevelScalar(value, ref context);
    }
    public static void SetMute(bool value) {
      Guid context = Guid.Empty;
      GetDefaultPlaybackVolume().SetMute(value, ref context);
    }
    public static void SetChannelVolume(uint channel, float value) {
      Guid context = Guid.Empty;
      GetDefaultPlaybackVolume().SetChannelVolumeLevelScalar(channel, value, ref context);
    }
  }
}
'@

Add-Type -TypeDefinition $audioInterop -Language CSharp

if ($ProbeAudio) {
    $channels = [SoundDesk.CoreAudio]::GetChannelCount()
    $volume = [SoundDesk.CoreAudio]::GetMasterVolume()
    $muted = [SoundDesk.CoreAudio]::GetMute()
    "Default output: channels=$channels volume=$([math]::Round($volume * 100))% muted=$muted"
    return
}

$settingsFolder = Join-Path $env:APPDATA 'SoundDesk'
$settingsPath = Join-Path $settingsFolder 'settings.json'
$hasSavedSettings = $false
$settings = [ordered]@{
    volume = $null
    balance = 0
    mute = $false
    bass = 0
    mid = 0
    treble = 0
    mono = $false
    selectedPreset = 'Cân bằng'
    customPresets = @()
}
if (Test-Path -LiteralPath $settingsPath) {
    try {
        $saved = Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json
        foreach ($key in @('volume','balance','mute','bass','mid','treble','mono','selectedPreset','customPresets')) {
            if ($null -ne $saved.$key) { $settings[$key] = $saved.$key }
        }
        $hasSavedSettings = $null -ne $saved.volume
    } catch { }
}
if (-not $hasSavedSettings) {
    try { $settings.volume = [SoundDesk.CoreAudio]::GetMasterVolume() }
    catch { $settings.volume = 0.5 }
}

$apoCandidates = @(
    (Join-Path $env:ProgramFiles 'EqualizerAPO\config\config.txt'),
    (Join-Path ${env:ProgramFiles(x86)} 'EqualizerAPO\config\config.txt')
) | Where-Object { $_ -and (Test-Path -LiteralPath $_) }
$script:apoConfigPath = $apoCandidates | Select-Object -First 1
$script:eqIsAvailable = [bool]$script:apoConfigPath
$script:lastWriteError = $null
$script:muteState = [bool]$settings.mute
$script:busy = $true
$script:customPresets = @($settings.customPresets)

[xml]$xaml = @'
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="SoundDesk" Width="940" Height="790" MinWidth="800" MinHeight="690"
        WindowStartupLocation="CenterScreen" Background="#101116" Foreground="#F1F2F5"
        FontFamily="Segoe UI" FontSize="14" ResizeMode="CanResize">
  <Window.Resources>
    <Style TargetType="Button">
      <Setter Property="Foreground" Value="#F4F5F7"/><Setter Property="Background" Value="#252832"/>
      <Setter Property="BorderBrush" Value="#353945"/><Setter Property="BorderThickness" Value="1"/>
      <Setter Property="Padding" Value="14,10"/><Setter Property="Cursor" Value="Hand"/>
      <Setter Property="FontSize" Value="14"/><Setter Property="Template">
        <Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="10" Padding="{TemplateBinding Padding}"><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Border></ControlTemplate></Setter.Value>
      </Setter>
    </Style>
    <Style TargetType="Slider"><Setter Property="Foreground" Value="#73E0B0"/><Setter Property="VerticalAlignment" Value="Center"/></Style>
    <Style TargetType="TabItem"><Setter Property="Foreground" Value="#E6E8EC"/><Setter Property="Background" Value="#171920"/><Setter Property="Padding" Value="18,10"/><Setter Property="FontSize" Value="14"/></Style>
    <Style TargetType="CheckBox"><Setter Property="Foreground" Value="#D4D7DF"/><Setter Property="Margin" Value="0,6,14,6"/></Style>
  </Window.Resources>
  <Grid Margin="28">
    <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="*"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>
    <Grid Grid.Row="0" Margin="0,0,0,20">
      <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
      <StackPanel>
        <TextBlock Text="SOUNDDESK" FontSize="13" FontWeight="Bold" Foreground="#73E0B0"/>
        <TextBlock Text="Âm thanh theo cách của bạn" FontSize="28" FontWeight="SemiBold" Margin="0,3,0,2"/>
        <TextBlock Text="Đầu ra Windows mặc định · loa jack 3.5 mm" Foreground="#9CA2AF"/>
      </StackPanel>
      <StackPanel Grid.Column="1" HorizontalAlignment="Right" VerticalAlignment="Center" Width="260">
        <TextBlock x:Name="StatusText" Text="Đang kiểm tra audio…" Foreground="#F3C969" TextAlignment="Right" TextWrapping="Wrap"/>
        <Button x:Name="SetupButton" Content="Cài Equalizer APO" Margin="0,8,0,0" Padding="10,7" HorizontalAlignment="Right" Visibility="Collapsed"/>
      </StackPanel>
    </Grid>
    <Border Grid.Row="1" Background="#191C24" BorderBrush="#2C303A" BorderThickness="1" CornerRadius="14" Padding="18" Margin="0,0,0,14">
      <Grid>
        <Grid.ColumnDefinitions><ColumnDefinition Width="140"/><ColumnDefinition Width="*"/><ColumnDefinition Width="72"/></Grid.ColumnDefinitions>
        <StackPanel VerticalAlignment="Center"><TextBlock Text="ÂM LƯỢNG" FontSize="11" FontWeight="Bold" Foreground="#9CA2AF"/><Button x:Name="MuteButton" Content="Tắt tiếng" Padding="8,5" Margin="0,8,0,0"/></StackPanel>
        <Slider x:Name="VolumeSlider" Grid.Column="1" Minimum="0" Maximum="100" TickFrequency="1" IsMoveToPointEnabled="True" Margin="16,0"/>
        <TextBlock x:Name="VolumeValue" Grid.Column="2" Text="70%" FontSize="19" FontWeight="SemiBold" VerticalAlignment="Center" TextAlignment="Right"/>
      </Grid>
    </Border>
    <Border Grid.Row="2" Background="#191C24" BorderBrush="#2C303A" BorderThickness="1" CornerRadius="14" Padding="18" Margin="0,0,0,18">
      <Grid>
        <Grid.ColumnDefinitions><ColumnDefinition Width="85"/><ColumnDefinition Width="*"/><ColumnDefinition Width="100"/></Grid.ColumnDefinitions>
        <StackPanel VerticalAlignment="Center"><TextBlock Text="BALANCE" FontSize="11" FontWeight="Bold" Foreground="#9CA2AF"/><TextBlock Text="Trái / phải" FontSize="12" Foreground="#737987" Margin="0,3,0,0"/></StackPanel>
        <Grid Grid.Column="1" Margin="16,0">
          <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>
          <Grid><TextBlock Text="L" Foreground="#9CA2AF"/><TextBlock Text="R" Foreground="#9CA2AF" HorizontalAlignment="Right"/></Grid>
          <Slider x:Name="BalanceSlider" Grid.Row="1" Minimum="-100" Maximum="100" Value="0" TickFrequency="1" IsMoveToPointEnabled="True" Margin="0,4,0,0"/>
        </Grid>
        <TextBlock x:Name="BalanceValue" Grid.Column="2" Text="Giữa" FontWeight="SemiBold" VerticalAlignment="Center" TextAlignment="Right"/>
      </Grid>
    </Border>
    <TabControl x:Name="MainTabs" Grid.Row="3" Background="#101116" BorderBrush="#303440" BorderThickness="0" Padding="0">
      <TabItem Header="MẪU CÓ SẴN">
        <Grid Margin="4,20,4,10">
          <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="*"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>
          <TextBlock Text="Chọn chất âm" FontSize="20" FontWeight="SemiBold"/>
          <TextBlock Grid.Row="1" Text="Bấm một mẫu để áp dụng. Bạn không cần chỉnh các thanh thủ công." Foreground="#9CA2AF" Margin="0,5,0,16"/>
          <UniformGrid Grid.Row="2" Columns="3" Rows="2" HorizontalAlignment="Stretch" VerticalAlignment="Top">
            <Button x:Name="PresetFlat" Content="CÂN BẰNG&#10;Âm thanh tự nhiên" Margin="0,0,10,10" MinHeight="92"/>
            <Button x:Name="PresetMusic" Content="NGHE NHẠC&#10;Ấm và đầy đặn" Margin="0,0,10,10" MinHeight="92"/>
            <Button x:Name="PresetBass" Content="BASS DÀY&#10;Tăng tiếng trầm" Margin="0,0,0,10" MinHeight="92"/>
            <Button x:Name="PresetVoice" Content="RÕ GIỌNG&#10;Lời nói nổi bật" Margin="0,0,10,0" MinHeight="92"/>
            <Button x:Name="PresetMovie" Content="PHIM&#10;Tăng độ dày và sáng" Margin="0,0,10,0" MinHeight="92"/>
            <Button x:Name="PresetNight" Content="NGHE ĐÊM&#10;Êm, dễ nghe nhỏ" Margin="0" MinHeight="92"/>
          </UniformGrid>
          <StackPanel Grid.Row="3" Orientation="Horizontal" Margin="0,14,0,0">
            <Button x:Name="TestLeftButton" Content="Thử loa trái" Margin="0,0,10,0"/>
            <Button x:Name="TestRightButton" Content="Thử loa phải"/>
            <TextBlock Text="Mẫu riêng:" Foreground="#9CA2AF" VerticalAlignment="Center" Margin="24,0,8,0"/>
            <ComboBox x:Name="CustomPresetCombo" MinWidth="170" Padding="8,6" Background="#20232C" Foreground="#F1F2F5" BorderBrush="#373B46"/>
            <Button x:Name="ApplyCustomButton" Content="Dùng mẫu" Margin="8,0,0,0" Padding="10,7"/>
          </StackPanel>
        </Grid>
      </TabItem>
      <TabItem Header="TỰ CHỈNH">
        <Grid Margin="4,20,4,10">
          <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="*"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>
          <TextBlock Text="Chỉnh âm theo ý bạn" FontSize="20" FontWeight="SemiBold"/>
          <TextBlock Grid.Row="1" Text="Mỗi dải từ −12 đến +12 dB. EQ áp dụng toàn hệ thống khi Equalizer APO đã cài." Foreground="#9CA2AF" Margin="0,5,0,14"/>
          <Grid Grid.Row="2" Margin="0,8,0,8"><Grid.ColumnDefinitions><ColumnDefinition Width="105"/><ColumnDefinition Width="*"/><ColumnDefinition Width="70"/></Grid.ColumnDefinitions><TextBlock Text="BASS" FontWeight="Bold" Foreground="#E7B85A" VerticalAlignment="Center"/><Slider x:Name="BassSlider" Grid.Column="1" Minimum="-12" Maximum="12" Value="0" TickFrequency="0.5" IsMoveToPointEnabled="True"/><TextBlock x:Name="BassValue" Grid.Column="2" Text="0.0 dB" TextAlignment="Right" VerticalAlignment="Center"/></Grid>
          <Grid Grid.Row="3" Margin="0,8,0,8"><Grid.ColumnDefinitions><ColumnDefinition Width="105"/><ColumnDefinition Width="*"/><ColumnDefinition Width="70"/></Grid.ColumnDefinitions><TextBlock Text="MID / GIỌNG" FontWeight="Bold" Foreground="#73E0B0" VerticalAlignment="Center"/><Slider x:Name="MidSlider" Grid.Column="1" Minimum="-12" Maximum="12" Value="0" TickFrequency="0.5" IsMoveToPointEnabled="True"/><TextBlock x:Name="MidValue" Grid.Column="2" Text="0.0 dB" TextAlignment="Right" VerticalAlignment="Center"/></Grid>
          <Grid Grid.Row="4" Margin="0,8,0,8"><Grid.ColumnDefinitions><ColumnDefinition Width="105"/><ColumnDefinition Width="*"/><ColumnDefinition Width="70"/></Grid.ColumnDefinitions><TextBlock Text="TREBLE" FontWeight="Bold" Foreground="#75B9F5" VerticalAlignment="Center"/><Slider x:Name="TrebleSlider" Grid.Column="1" Minimum="-12" Maximum="12" Value="0" TickFrequency="0.5" IsMoveToPointEnabled="True"/><TextBlock x:Name="TrebleValue" Grid.Column="2" Text="0.0 dB" TextAlignment="Right" VerticalAlignment="Center"/></Grid>
          <StackPanel Grid.Row="5" Orientation="Horizontal" Margin="0,18,0,0" VerticalAlignment="Bottom">
            <CheckBox x:Name="MonoCheck" Content="Mono (trộn hai kênh)" VerticalAlignment="Center"/>
            <TextBox x:Name="CustomNameBox" Width="180" Padding="9,7" Background="#20232C" Foreground="#F1F2F5" BorderBrush="#373B46" VerticalContentAlignment="Center" Margin="14,0,0,0"/>
            <Button x:Name="SavePresetButton" Content="Lưu mẫu riêng" Margin="8,0,0,0"/>
            <Button x:Name="ResetButton" Content="Đặt lại" Margin="8,0,0,0"/>
          </StackPanel>
        </Grid>
      </TabItem>
    </TabControl>
    <TextBlock Grid.Row="4" Text="SoundDesk điều chỉnh âm thanh của thiết bị phát mặc định trong Windows." Foreground="#737987" FontSize="12" Margin="0,14,0,0"/>
  </Grid>
</Window>
'@

$reader = New-Object System.Xml.XmlNodeReader $xaml
$window = [Windows.Markup.XamlReader]::Load($reader)
function Find-Control([string]$name) { $window.FindName($name) }
$controls = @{}
foreach ($name in @('StatusText','SetupButton','VolumeSlider','VolumeValue','MuteButton','BalanceSlider','BalanceValue','BassSlider','BassValue','MidSlider','MidValue','TrebleSlider','TrebleValue','MonoCheck','ResetButton','CustomNameBox','SavePresetButton','CustomPresetCombo','ApplyCustomButton','TestLeftButton','TestRightButton','PresetFlat','PresetMusic','PresetBass','PresetVoice','PresetMovie','PresetNight')) { $controls[$name] = Find-Control $name }

function Save-Settings {
    try {
        if (-not (Test-Path -LiteralPath $settingsFolder)) { New-Item -ItemType Directory -Path $settingsFolder -Force | Out-Null }
        $settings.volume = [double]$controls.VolumeSlider.Value / 100
        $settings.balance = [int]$controls.BalanceSlider.Value
        $settings.mute = [bool]$script:muteState
        $settings.bass = [double]$controls.BassSlider.Value
        $settings.mid = [double]$controls.MidSlider.Value
        $settings.treble = [double]$controls.TrebleSlider.Value
        $settings.mono = [bool]$controls.MonoCheck.IsChecked
        $settings.customPresets = @($script:customPresets)
        $settings | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $settingsPath -Encoding UTF8
    } catch { }
}

function Update-BalanceLabel {
    $value = [int][math]::Round($controls.BalanceSlider.Value)
    if ($value -lt -1) { $controls.BalanceValue.Text = "Trái $([math]::Abs($value))%" }
    elseif ($value -gt 1) { $controls.BalanceValue.Text = "Phải $value%" }
    else { $controls.BalanceValue.Text = 'Giữa' }
}

function Set-EndpointVolume([double]$percent) {
    try {
        $volume = [single]([math]::Max(0, [math]::Min(100, $percent)) / 100)
        [SoundDesk.CoreAudio]::SetMasterVolume($volume)
        [SoundDesk.CoreAudio]::SetMute([bool]$script:muteState)
        $channels = [SoundDesk.CoreAudio]::GetChannelCount()
        if ($channels -ge 2) {
            $balance = [int]$controls.BalanceSlider.Value
            $left = 1.0; $right = 1.0
            if ($balance -lt 0) { $right = (100 + $balance) / 100.0 }
            elseif ($balance -gt 0) { $left = (100 - $balance) / 100.0 }
            [SoundDesk.CoreAudio]::SetChannelVolume(0, [single]$left)
            [SoundDesk.CoreAudio]::SetChannelVolume(1, [single]$right)
        }
        return $true
    } catch {
        $controls.StatusText.Text = 'Không đọc được đầu ra âm thanh mặc định của Windows.'
        $controls.StatusText.Foreground = '#F07878'
        return $false
    }
}

function Write-EqualizerConfig {
    if (-not $script:eqIsAvailable) { return }
    $bass = [math]::Round([double]$controls.BassSlider.Value, 1)
    $mid = [math]::Round([double]$controls.MidSlider.Value, 1)
    $treble = [math]::Round([double]$controls.TrebleSlider.Value, 1)
    $maxBoost = [math]::Max(0, [math]::Max($bass, [math]::Max($mid, $treble)))
    $preamp = [math]::Round(-$maxBoost, 1)
    $lines = @(
        '# SoundDesk managed EQ. Edit settings in SoundDesk.',
        "Preamp: $preamp dB",
        "Filter: ON LS Fc 110 Hz Gain $bass dB Q 0.70",
        "Filter: ON PK Fc 1000 Hz Gain $mid dB Q 1.00",
        "Filter: ON HS Fc 8500 Hz Gain $treble dB Q 0.70"
    )
    if ([bool]$controls.MonoCheck.IsChecked) { $lines += 'Copy: L=0.5*L+0.5*R R=0.5*L+0.5*R' }
    try {
        $dir = Split-Path -Parent $script:apoConfigPath
        $managedPath = Join-Path $dir 'SoundDesk.txt'
        $backupPath = Join-Path $dir 'SoundDesk.backup.txt'
        $lines | Set-Content -LiteralPath $managedPath -Encoding ASCII
        $content = Get-Content -LiteralPath $script:apoConfigPath -Raw
        if (-not (Test-Path -LiteralPath $backupPath)) {
            Set-Content -LiteralPath $backupPath -Value $content -Encoding UTF8
        }
        $startMarker = '# BEGIN SOUNDDESK'
        $endMarker = '# END SOUNDDESK'
        $block = "$startMarker`r`nInclude: SoundDesk.txt`r`n$endMarker"
        $pattern = '(?ms)^# BEGIN SOUNDDESK\r?\n.*?^# END SOUNDDESK(?:\r?\n)?'
        if ([regex]::IsMatch($content, $pattern)) { $content = [regex]::Replace($content, $pattern, "$block`r`n") }
        else { $content = $content.TrimEnd() + "`r`n`r`n$block`r`n" }
        Set-Content -LiteralPath $script:apoConfigPath -Value $content -Encoding UTF8
        $script:lastWriteError = $null
        $controls.StatusText.Text = 'EQ đang hoạt động · Equalizer APO'
        $controls.StatusText.Foreground = '#73E0B0'
    } catch {
        $script:lastWriteError = $_.Exception.Message
        $controls.StatusText.Text = 'Không ghi được cấu hình EQ. Thử mở SoundDesk bằng Run as administrator.'
        $controls.StatusText.Foreground = '#F07878'
    }
}

function Refresh-Readouts {
    $controls.VolumeValue.Text = "$([int][math]::Round($controls.VolumeSlider.Value))%"
    $controls.BassValue.Text = ('{0:+0.0;-0.0;0.0} dB' -f $controls.BassSlider.Value)
    $controls.MidValue.Text = ('{0:+0.0;-0.0;0.0} dB' -f $controls.MidSlider.Value)
    $controls.TrebleValue.Text = ('{0:+0.0;-0.0;0.0} dB' -f $controls.TrebleSlider.Value)
    Update-BalanceLabel
    $controls.MuteButton.Content = if ($script:muteState) { 'Bật tiếng' } else { 'Tắt tiếng' }
}

function Apply-EQValues([double]$bass, [double]$mid, [double]$treble, [string]$label) {
    $controls.BassSlider.Value = $bass
    $controls.MidSlider.Value = $mid
    $controls.TrebleSlider.Value = $treble
    $settings.selectedPreset = $label
    Refresh-Readouts
    Write-EqualizerConfig
    Save-Settings
}

$presetMap = @{
    'Cân bằng' = @(0, 0, 0)
    'Nghe nhạc' = @(3.0, 0.0, 1.5)
    'Bass dày' = @(5.5, 0.0, 1.0)
    'Rõ giọng' = @(-1.0, 3.5, 1.5)
    'Phim' = @(2.5, 1.0, 2.0)
    'Nghe đêm' = @(-2.0, 2.0, 0.0)
}

function Load-CustomPresetList {
    $controls.CustomPresetCombo.Items.Clear()
    foreach ($preset in $script:customPresets) { [void]$controls.CustomPresetCombo.Items.Add([string]$preset.name) }
    if ($controls.CustomPresetCombo.Items.Count -gt 0) { $controls.CustomPresetCombo.SelectedIndex = 0 }
}

$controls.VolumeSlider.Value = [math]::Max(0, [math]::Min(100, [double]$settings.volume * 100))
$controls.BalanceSlider.Value = [math]::Max(-100, [math]::Min(100, [int]$settings.balance))
$controls.BassSlider.Value = [math]::Max(-12, [math]::Min(12, [double]$settings.bass))
$controls.MidSlider.Value = [math]::Max(-12, [math]::Min(12, [double]$settings.mid))
$controls.TrebleSlider.Value = [math]::Max(-12, [math]::Min(12, [double]$settings.treble))
$controls.MonoCheck.IsChecked = [bool]$settings.mono
$script:muteState = [bool]$settings.mute
Refresh-Readouts
Load-CustomPresetList

if ($script:eqIsAvailable) {
    $controls.StatusText.Text = 'Equalizer APO được cài · sẵn sàng chỉnh EQ'
    $controls.StatusText.Foreground = '#73E0B0'
} else {
    $controls.StatusText.Text = 'Âm lượng và balance dùng được · cần Equalizer APO để chỉnh EQ toàn hệ thống'
    $controls.StatusText.Foreground = '#F3C969'
    $controls.SetupButton.Visibility = 'Visible'
}

$controls.VolumeSlider.Add_ValueChanged({
    if (-not $script:busy) { Refresh-Readouts; [void](Set-EndpointVolume $controls.VolumeSlider.Value); Save-Settings }
})
$controls.BalanceSlider.Add_ValueChanged({
    if (-not $script:busy) { Refresh-Readouts; [void](Set-EndpointVolume $controls.VolumeSlider.Value); Save-Settings }
})
$controls.BassSlider.Add_ValueChanged({ if (-not $script:busy) { Refresh-Readouts; Write-EqualizerConfig; Save-Settings } })
$controls.MidSlider.Add_ValueChanged({ if (-not $script:busy) { Refresh-Readouts; Write-EqualizerConfig; Save-Settings } })
$controls.TrebleSlider.Add_ValueChanged({ if (-not $script:busy) { Refresh-Readouts; Write-EqualizerConfig; Save-Settings } })
$controls.MonoCheck.Add_Click({ if (-not $script:busy) { Write-EqualizerConfig; Save-Settings } })
$controls.MuteButton.Add_Click({ $script:muteState = -not $script:muteState; Refresh-Readouts; [void](Set-EndpointVolume $controls.VolumeSlider.Value); Save-Settings })
$controls.SetupButton.Add_Click({ Start-Process 'https://sourceforge.net/projects/equalizerapo/' })

$controls.PresetFlat.Add_Click({ Apply-EQValues 0 0 0 'Cân bằng' })
$controls.PresetMusic.Add_Click({ Apply-EQValues 3.0 0.0 1.5 'Nghe nhạc' })
$controls.PresetBass.Add_Click({ Apply-EQValues 5.5 0.0 1.0 'Bass dày' })
$controls.PresetVoice.Add_Click({ Apply-EQValues -1.0 3.5 1.5 'Rõ giọng' })
$controls.PresetMovie.Add_Click({ Apply-EQValues 2.5 1.0 2.0 'Phim' })
$controls.PresetNight.Add_Click({ Apply-EQValues -2.0 2.0 0.0 'Nghe đêm' })
$controls.ResetButton.Add_Click({ Apply-EQValues 0 0 0 'Cân bằng'; $controls.BalanceSlider.Value = 0; $controls.MonoCheck.IsChecked = $false; Refresh-Readouts; [void](Set-EndpointVolume $controls.VolumeSlider.Value); Save-Settings })

$controls.SavePresetButton.Add_Click({
    $name = ([string]$controls.CustomNameBox.Text).Trim()
    if ([string]::IsNullOrWhiteSpace($name)) { [System.Windows.MessageBox]::Show('Nhập tên mẫu trước khi lưu.', 'SoundDesk', 'OK', 'Information') | Out-Null; return }
    $script:customPresets = @($script:customPresets | Where-Object { $_.name -ne $name })
    $script:customPresets += [pscustomobject]@{ name = $name; bass = [double]$controls.BassSlider.Value; mid = [double]$controls.MidSlider.Value; treble = [double]$controls.TrebleSlider.Value; mono = [bool]$controls.MonoCheck.IsChecked }
    Load-CustomPresetList
    $controls.CustomPresetCombo.SelectedItem = $name
    Save-Settings
    [System.Windows.MessageBox]::Show("Đã lưu mẫu '$name'.", 'SoundDesk', 'OK', 'Information') | Out-Null
})
$controls.ApplyCustomButton.Add_Click({
    $name = [string]$controls.CustomPresetCombo.SelectedItem
    $preset = $script:customPresets | Where-Object { $_.name -eq $name } | Select-Object -First 1
    if ($preset) { Apply-EQValues ([double]$preset.bass) ([double]$preset.mid) ([double]$preset.treble) $name; $controls.MonoCheck.IsChecked = [bool]$preset.mono; Write-EqualizerConfig; Save-Settings }
})

function Play-SpeakerTest([bool]$leftOnly) {
    try {
        $sampleRate = 44100; $samples = 11025; $dataBytes = $samples * 4
        $memory = New-Object System.IO.MemoryStream
        $writer = New-Object System.IO.BinaryWriter($memory)
        $writer.Write([byte[]][Text.Encoding]::ASCII.GetBytes('RIFF')); $writer.Write([int](36 + $dataBytes)); $writer.Write([byte[]][Text.Encoding]::ASCII.GetBytes('WAVE'))
        $writer.Write([byte[]][Text.Encoding]::ASCII.GetBytes('fmt ')); $writer.Write([int]16); $writer.Write([short]1); $writer.Write([short]2); $writer.Write([int]$sampleRate); $writer.Write([int]($sampleRate * 4)); $writer.Write([short]4); $writer.Write([short]16)
        $writer.Write([byte[]][Text.Encoding]::ASCII.GetBytes('data')); $writer.Write([int]$dataBytes)
        for ($i = 0; $i -lt $samples; $i++) {
            $sample = [int16]([math]::Sin(2 * [math]::PI * 440 * $i / $sampleRate) * 4500)
            $writer.Write([int16]$(if ($leftOnly) { $sample } else { 0 }))
            $writer.Write([int16]$(if ($leftOnly) { 0 } else { $sample }))
        }
        $writer.Flush(); $memory.Position = 0
        $player = New-Object System.Media.SoundPlayer($memory)
        $script:audioPlayers = @($player, $memory)
        $player.Play()
    } catch { [System.Windows.MessageBox]::Show('Không thể phát thử âm thanh trên thiết bị hiện tại.', 'SoundDesk', 'OK', 'Warning') | Out-Null }
}
$controls.TestLeftButton.Add_Click({ Play-SpeakerTest $true })
$controls.TestRightButton.Add_Click({ Play-SpeakerTest $false })

$window.Add_Closed({ Save-Settings })
$script:busy = $false
[void](Set-EndpointVolume ([double]$controls.VolumeSlider.Value))
Write-EqualizerConfig
$window.ShowDialog() | Out-Null
