using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

partial class ControlCenter {
    // Scope the control templates to the configuration windows. Overlays use their own input surfaces.
    static readonly ResourceDictionary templates=(ResourceDictionary)XamlReader.Parse(@"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
    <Style TargetType='ScrollBar'>
        <Setter Property='Width' Value='11'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='ScrollBar'>
                    <Track x:Name='PART_Track' IsDirectionReversed='True' Orientation='Vertical'>
                        <Track.Resources>
                            <Style TargetType='RepeatButton'>
                                <Setter Property='Template'>
                                    <Setter.Value>
                                        <ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate>
                                    </Setter.Value>
                                </Setter>
                            </Style>
                        </Track.Resources>
                        <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand'/></Track.DecreaseRepeatButton>
                        <Track.Thumb>
                            <Thumb>
                                <Thumb.Template>
                                    <ControlTemplate TargetType='Thumb'>
                                        <Border Background='{DynamicResource Ink}' Opacity='.3' CornerRadius='3' Margin='4,0,1,0'/>
                                    </ControlTemplate>
                                </Thumb.Template>
                            </Thumb>
                        </Track.Thumb>
                        <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand'/></Track.IncreaseRepeatButton>
                    </Track>
                    <ControlTemplate.Triggers>
                        <Trigger Property='Orientation' Value='Horizontal'>
                            <Setter TargetName='PART_Track' Property='Orientation' Value='Horizontal'/>
                            <Setter TargetName='PART_Track' Property='IsDirectionReversed' Value='False'/>
                            <Setter Property='Width' Value='Auto'/>
                            <Setter Property='Height' Value='10'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>
    <Style TargetType='TextBox'>
        <Setter Property='Foreground' Value='{DynamicResource Ink}'/>
        <Setter Property='CaretBrush' Value='{DynamicResource Ink}'/>
        <Setter Property='Background' Value='{DynamicResource Fill}'/>
        <Setter Property='BorderBrush' Value='Transparent'/>
        <Setter Property='MinHeight' Value='30'/>
        <Setter Property='Padding' Value='8,2'/>
        <Setter Property='Margin' Value='0,0,5,0'/>
        <Setter Property='VerticalContentAlignment' Value='Center'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='TextBox'>
                    <Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'
                            CornerRadius='7' BorderThickness='1'>
                        <ScrollViewer x:Name='PART_ContentHost'/>
                    </Border>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
        <Style.Triggers>
            <Trigger Property='IsKeyboardFocused' Value='True'><Setter Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger>
        </Style.Triggers>
    </Style>
    <Style TargetType='ComboBoxItem'>
        <Setter Property='Foreground' Value='{DynamicResource Ink}'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='ComboBoxItem'>
                    <Border x:Name='row' Padding='10,6' Background='Transparent' CornerRadius='6'>
                        <ContentPresenter/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsSelected' Value='True'>
                            <Setter TargetName='row' Property='Background' Value='{DynamicResource Fill}'/>
                        </Trigger>
                        <Trigger Property='IsHighlighted' Value='True'>
                            <Setter TargetName='row' Property='Background' Value='{DynamicResource Hover}'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>
    <Style TargetType='ComboBox'>
        <Setter Property='Foreground' Value='{DynamicResource Ink}'/>
        <Setter Property='MinHeight' Value='32'/>
        <Setter Property='MaxDropDownHeight' Value='330'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='ComboBox'>
                    <Grid>
                        <ToggleButton Focusable='False' ClickMode='Press' Cursor='Hand'
                                      IsChecked='{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}'>
                            <ToggleButton.Template>
                                <ControlTemplate TargetType='ToggleButton'>
                                    <Border Background='{DynamicResource Fill}' CornerRadius='8'>
                                        <Path Data='M0 0 L4 4 8 0' StrokeThickness='1.5' Stroke='{DynamicResource Ink}'
                                              HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,11,0'/>
                                    </Border>
                                </ControlTemplate>
                            </ToggleButton.Template>
                        </ToggleButton>
                        <ContentPresenter IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}'
                                          Margin='11,0,28,0' VerticalAlignment='Center' ClipToBounds='True'/>
                        <Popup x:Name='PART_Popup' Placement='Bottom' AllowsTransparency='True' IsOpen='{TemplateBinding IsDropDownOpen}'>
                            <Border Background='{DynamicResource MenuFill}' MinWidth='{TemplateBinding ActualWidth}'
                                    MaxHeight='{TemplateBinding MaxDropDownHeight}' CornerRadius='9' Padding='5'
                                    BorderThickness='1' BorderBrush='{DynamicResource Fill}'>
                                <ScrollViewer VerticalScrollBarVisibility='Auto'><ItemsPresenter/></ScrollViewer>
                            </Border>
                        </Popup>
                    </Grid>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>
</ResourceDictionary>");
    void StyleControls(Window window) {
        var resources=window.Resources;
        if(!resources.MergedDictionaries.Contains(templates)) resources.MergedDictionaries.Add(templates);
        resources["Ink"]=ink;
        resources["Fill"]=control;
        resources["Hover"]=selection;
        resources["Accent"]=green;
        resources["MenuFill"]=Paint(night?"#303440":"#FBFCFF");
    }
}
