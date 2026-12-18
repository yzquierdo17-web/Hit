using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using Hilt.Core.Model;

namespace Hilt.App;

/// <summary>
/// The Hilt look: deep-space dark, violet→cyan "saber" accents, rounded controls, toggle switches,
/// glowing primary buttons, slim scrollbars. Styles are implicit, so every control built in code picks them up.
/// </summary>
public static class Theme
{
    public static string? LastError { get; private set; }

    public static bool Apply(Application app)
    {
        try
        {
            var dict = (ResourceDictionary)XamlReader.Parse(Xaml);
            app.Resources.MergedDictionaries.Add(dict);
            return true;
        }
        catch (Exception e)
        {
            LastError = e.Message;
            // Never block startup over styling — fall back to the plain look and log why.
            try { File.AppendAllText(Path.Combine(Path.GetDirectoryName(AppSettings.FilePath)!, "crash.log"), $"{DateTime.Now:s} theme: {e}\n\n"); } catch { }
            return false;
        }
    }

    public static Style? Get(string key) => Application.Current?.TryFindResource(key) as Style;

    // ---- dark Windows title bar (Windows 10 20H1+ / 11) ----
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    public static void DarkTitleBar(Window w)
    {
        w.SourceInitialized += (_, _) =>
        {
            try
            {
                var h = new WindowInteropHelper(w).Handle;
                int on = 1; DwmSetWindowAttribute(h, 20, ref on, 4);             // immersive dark mode
                int caption = 0x00181210; DwmSetWindowAttribute(h, 35, ref caption, 4); // caption colour (BGR) = #101218
                int border = 0x00FF5C9B; DwmSetWindowAttribute(h, 34, ref border, 4);  // border colour = accent violet
                int corner = 2; DwmSetWindowAttribute(h, 33, ref corner, 4);           // rounded corners
            }
            catch { }
        };
    }

    private const string Xaml = """
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
  <SolidColorBrush x:Key="BgBrush" Color="#0E0F15"/>
  <SolidColorBrush x:Key="PanelBrush" Color="#171824"/>
  <SolidColorBrush x:Key="Panel2Brush" Color="#20212F"/>
  <SolidColorBrush x:Key="Panel3Brush" Color="#2A2B3D"/>
  <SolidColorBrush x:Key="LineBrush" Color="#2E2F45"/>
  <SolidColorBrush x:Key="TextBrush" Color="#ECECF5"/>
  <SolidColorBrush x:Key="DimBrush" Color="#8E90AA"/>
  <SolidColorBrush x:Key="AccentBrush" Color="#9B5CFF"/>
  <LinearGradientBrush x:Key="SaberBrush" StartPoint="0,0" EndPoint="1,1">
    <GradientStop Color="#9B5CFF" Offset="0"/>
    <GradientStop Color="#5B8CFF" Offset="0.55"/>
    <GradientStop Color="#35D0BA" Offset="1"/>
  </LinearGradientBrush>

  <Style TargetType="ToolTip">
    <Setter Property="Background" Value="#20212F"/>
    <Setter Property="Foreground" Value="#ECECF5"/>
    <Setter Property="BorderBrush" Value="#3A3B55"/>
    <Setter Property="Padding" Value="10,6"/>
    <Setter Property="MaxWidth" Value="380"/>
    <Setter Property="ContentTemplate">
      <Setter.Value>
        <DataTemplate><TextBlock Text="{Binding}" TextWrapping="Wrap"/></DataTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Buttons -->
  <Style TargetType="Button">
    <Setter Property="Foreground" Value="#ECECF5"/>
    <Setter Property="Background" Value="#20212F"/>
    <Setter Property="BorderBrush" Value="#34354D"/>
    <Setter Property="Padding" Value="14,7"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="FontSize" Value="13"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Button">
          <Border x:Name="b" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1" CornerRadius="10" Padding="{TemplateBinding Padding}">
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="b" Property="Background" Value="#2A2B3D"/>
              <Setter TargetName="b" Property="BorderBrush" Value="#9B5CFF"/>
            </Trigger>
            <Trigger Property="IsPressed" Value="True">
              <Setter TargetName="b" Property="Background" Value="#33254F"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="b" Property="Opacity" Value="0.4"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key="Primary" TargetType="Button" BasedOn="{StaticResource {x:Type Button}}">
    <Setter Property="Foreground" Value="White"/>
    <Setter Property="FontWeight" Value="SemiBold"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Button">
          <Border x:Name="b" CornerRadius="10" Padding="{TemplateBinding Padding}" Background="{StaticResource SaberBrush}">
            <Border.Effect>
              <DropShadowEffect Color="#9B5CFF" BlurRadius="14" ShadowDepth="0" Opacity="0.45"/>
            </Border.Effect>
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="b" Property="Effect">
                <Setter.Value><DropShadowEffect Color="#9B5CFF" BlurRadius="24" ShadowDepth="0" Opacity="0.8"/></Setter.Value>
              </Setter>
            </Trigger>
            <Trigger Property="IsPressed" Value="True">
              <Setter TargetName="b" Property="Opacity" Value="0.85"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="b" Property="Opacity" Value="0.35"/>
              <Setter TargetName="b" Property="Effect" Value="{x:Null}"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Toggle switch (all CheckBoxes) -->
  <Style TargetType="CheckBox">
    <Setter Property="Foreground" Value="#ECECF5"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="CheckBox">
          <StackPanel Orientation="Horizontal" Background="Transparent">
            <Grid Width="40" Height="22" VerticalAlignment="Center">
              <Border x:Name="track" CornerRadius="11" Background="#2A2B3D" BorderBrush="#3A3B55" BorderThickness="1"/>
              <Ellipse x:Name="thumb" Width="16" Height="16" Fill="#8E90AA" HorizontalAlignment="Left" Margin="3,0,0,0">
                <Ellipse.RenderTransform><TranslateTransform X="0"/></Ellipse.RenderTransform>
              </Ellipse>
            </Grid>
            <ContentPresenter Margin="10,0,0,0" VerticalAlignment="Center"/>
          </StackPanel>
          <ControlTemplate.Triggers>
            <Trigger Property="IsChecked" Value="True">
              <Setter TargetName="track" Property="Background" Value="{StaticResource SaberBrush}"/>
              <Setter TargetName="track" Property="BorderBrush" Value="#9B5CFF"/>
              <Setter TargetName="thumb" Property="Fill" Value="White"/>
              <Setter TargetName="thumb" Property="Margin" Value="21,0,0,0"/>
            </Trigger>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="track" Property="BorderBrush" Value="#9B5CFF"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter Property="Opacity" Value="0.4"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Slider -->
  <Style x:Key="SliderFill" TargetType="RepeatButton">
    <Setter Property="Focusable" Value="False"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="RepeatButton">
          <Border Height="5" CornerRadius="3" Background="{StaticResource SaberBrush}"/>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key="SliderRest" TargetType="RepeatButton">
    <Setter Property="Focusable" Value="False"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="RepeatButton">
          <Border Height="5" CornerRadius="3" Background="#2A2B3D"/>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key="SliderThumb" TargetType="Thumb">
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Thumb">
          <Ellipse x:Name="e" Width="16" Height="16" Fill="White" Stroke="#9B5CFF" StrokeThickness="3">
            <Ellipse.Effect><DropShadowEffect Color="#9B5CFF" BlurRadius="10" ShadowDepth="0" Opacity="0.6"/></Ellipse.Effect>
          </Ellipse>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="e" Property="StrokeThickness" Value="4"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType="Slider">
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Slider">
          <Grid Height="22" Background="Transparent">
            <Track x:Name="PART_Track">
              <Track.DecreaseRepeatButton><RepeatButton Style="{StaticResource SliderFill}" Command="Slider.DecreaseLarge"/></Track.DecreaseRepeatButton>
              <Track.IncreaseRepeatButton><RepeatButton Style="{StaticResource SliderRest}" Command="Slider.IncreaseLarge"/></Track.IncreaseRepeatButton>
              <Track.Thumb><Thumb Style="{StaticResource SliderThumb}"/></Track.Thumb>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Text boxes -->
  <Style TargetType="TextBox">
    <Setter Property="Foreground" Value="#ECECF5"/>
    <Setter Property="Background" Value="#20212F"/>
    <Setter Property="BorderBrush" Value="#34354D"/>
    <Setter Property="CaretBrush" Value="#ECECF5"/>
    <Setter Property="SelectionBrush" Value="#9B5CFF"/>
    <Setter Property="Padding" Value="8,5"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="TextBox">
          <Border x:Name="b" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1" CornerRadius="8">
            <ScrollViewer x:Name="PART_ContentHost" Margin="{TemplateBinding Padding}" VerticalAlignment="{TemplateBinding VerticalContentAlignment}"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="#9B5CFF"/></Trigger>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="#5A5B80"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Combo boxes -->
  <Style x:Key="ComboToggle" TargetType="ToggleButton">
    <Setter Property="Focusable" Value="False"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ToggleButton">
          <Border x:Name="b" Background="#20212F" BorderBrush="#34354D" BorderThickness="1" CornerRadius="8">
            <Path x:Name="arrow" HorizontalAlignment="Right" VerticalAlignment="Center" Margin="0,0,12,0" Data="M0,0 L5,5 L10,0" Stroke="#8E90AA" StrokeThickness="2"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="#9B5CFF"/></Trigger>
            <Trigger Property="IsChecked" Value="True">
              <Setter TargetName="b" Property="BorderBrush" Value="#9B5CFF"/>
              <Setter TargetName="arrow" Property="Stroke" Value="#ECECF5"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType="ComboBox">
    <Setter Property="Foreground" Value="#ECECF5"/>
    <Setter Property="MinHeight" Value="32"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ComboBox">
          <Grid>
            <ToggleButton Style="{StaticResource ComboToggle}" IsChecked="{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}"/>
            <ContentPresenter IsHitTestVisible="False" Margin="10,0,30,0" VerticalAlignment="Center"
                              Content="{TemplateBinding SelectionBoxItem}" ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}"/>
            <Popup IsOpen="{TemplateBinding IsDropDownOpen}" Placement="Bottom" AllowsTransparency="True" Focusable="False" PopupAnimation="Fade">
              <Border Background="#1B1C29" BorderBrush="#3A3B55" BorderThickness="1" CornerRadius="10" Margin="0,4,0,0" Padding="4"
                      MinWidth="{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}" MaxHeight="360">
                <ScrollViewer><ItemsPresenter/></ScrollViewer>
              </Border>
            </Popup>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType="ComboBoxItem">
    <Setter Property="Foreground" Value="#ECECF5"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ComboBoxItem">
          <Border x:Name="b" CornerRadius="6" Padding="10,6" Background="Transparent"><ContentPresenter/></Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsHighlighted" Value="True"><Setter TargetName="b" Property="Background" Value="#2A2B3D"/></Trigger>
            <Trigger Property="IsSelected" Value="True"><Setter TargetName="b" Property="Background" Value="#33254F"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Lists -->
  <Style TargetType="ListBox">
    <Setter Property="Background" Value="#14151F"/>
    <Setter Property="BorderBrush" Value="#2E2F45"/>
    <Setter Property="Foreground" Value="#ECECF5"/>
    <Setter Property="Padding" Value="4"/>
  </Style>
  <Style TargetType="ListBoxItem">
    <Setter Property="Foreground" Value="#ECECF5"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ListBoxItem">
          <Border x:Name="b" CornerRadius="8" Padding="{TemplateBinding Padding}" Margin="0,1" Background="Transparent">
            <ContentPresenter/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="Background" Value="#20212F"/></Trigger>
            <Trigger Property="IsSelected" Value="True"><Setter TargetName="b" Property="Background" Value="#2B2245"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Sidebar navigation item: glowing saber bar on the selected page -->
  <Style x:Key="NavItem" TargetType="ListBoxItem">
    <Setter Property="Foreground" Value="#B4B6CC"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ListBoxItem">
          <Grid Margin="0,2">
            <Border x:Name="b" CornerRadius="10" Background="Transparent" Padding="14,10"><ContentPresenter/></Border>
            <Border x:Name="bar" Width="4" CornerRadius="2" HorizontalAlignment="Left" Margin="0,8" Background="{StaticResource SaberBrush}" Opacity="0">
              <Border.Effect><DropShadowEffect Color="#9B5CFF" BlurRadius="12" ShadowDepth="0" Opacity="0.9"/></Border.Effect>
            </Border>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="Background" Value="#1D1E2C"/></Trigger>
            <Trigger Property="IsSelected" Value="True">
              <Setter TargetName="b" Property="Background" Value="#241E3A"/>
              <Setter TargetName="bar" Property="Opacity" Value="1"/>
              <Setter Property="Foreground" Value="White"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Progress bars -->
  <Style TargetType="ProgressBar">
    <Setter Property="Height" Value="8"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ProgressBar">
          <Grid>
            <Border x:Name="PART_Track" CornerRadius="4" Background="#2A2B3D"/>
            <Border x:Name="PART_Indicator" CornerRadius="4" HorizontalAlignment="Left" Background="{StaticResource SaberBrush}"/>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Slim scrollbars -->
  <Style x:Key="ScrollThumb" TargetType="Thumb">
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Thumb"><Border x:Name="t" CornerRadius="4" Background="#3A3B55"/>
          <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="t" Property="Background" Value="#9B5CFF"/></Trigger></ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType="ScrollBar">
    <Setter Property="Width" Value="8"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ScrollBar">
          <Track x:Name="PART_Track" IsDirectionReversed="True">
            <Track.Thumb><Thumb Style="{StaticResource ScrollThumb}" Margin="1"/></Track.Thumb>
          </Track>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
    <Style.Triggers>
      <Trigger Property="Orientation" Value="Horizontal">
        <Setter Property="Width" Value="Auto"/>
        <Setter Property="Height" Value="8"/>
        <Setter Property="Template">
          <Setter.Value>
            <ControlTemplate TargetType="ScrollBar">
              <Track x:Name="PART_Track" IsDirectionReversed="False">
                <Track.Thumb><Thumb Style="{StaticResource ScrollThumb}" Margin="1"/></Track.Thumb>
              </Track>
            </ControlTemplate>
          </Setter.Value>
        </Setter>
      </Trigger>
    </Style.Triggers>
  </Style>
</ResourceDictionary>
""";
}
