using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LemonPet {
    internal static class Arkfield {
        static SolidColorBrush Solid(byte r,byte g,byte b) {
            var brush=new SolidColorBrush(Color.FromRgb(r,g,b));
            brush.Freeze();
            return brush;
        }
        internal static readonly Brush Ink=Solid(23,26,26);
        internal static readonly Brush Signal=Solid(246,251,36);
        internal static readonly Brush Stock=Solid(242,243,240);
        internal static readonly Brush Line=Solid(204,208,202);
        internal static readonly Brush Deep=Solid(39,46,45);
        internal static readonly Brush Light=Solid(255,255,252);
        internal static readonly Brush Down=Solid(218,227,31);

        // Follow the upward sweep of the green strand in Lemon's portrait.
        internal static Grid Masthead(UIElement content) {
            var panel=new Grid {Background=Ink, ClipToBounds=true};
            var accent=new System.Windows.Shapes.Path {
                Data=Geometry.Parse("M0 0H110L78 84H0Z M116 0H120L88 84H84Z"),
                HorizontalAlignment=HorizontalAlignment.Left,Width=120,
                Stretch=Stretch.Fill,Fill=Signal,IsHitTestVisible=false
            };
            panel.Children.Add(accent);
            panel.Children.Add(content);
            return panel;
        }
        internal static Grid DeviceHeading(string title,ImageSource image){
            var line=new DockPanel {Margin=new Thickness(12,0,10,0)};
            line.Children.Add(new Image {Source=image,Width=74,Height=74,Margin=new Thickness(0,6,36,-6)});
            line.Children.Add(new TextBlock {Text=title,Foreground=Light,FontWeight=FontWeights.Bold,
              FontSize=25,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});
            return Masthead(line);
        }
    }
    // Clip the visual only. The native Button keeps its rectangular keyboard and pointer target.
    public sealed class Bevel : Border {
        protected override void OnRenderSizeChanged(SizeChangedInfo info){
            base.OnRenderSizeChanged(info);
            double w=ActualWidth,h=ActualHeight,b=Math.Min(8,Math.Min(w,h)*.24);
            var outline=new StreamGeometry();
            using(var c=outline.Open()){
                c.BeginFigure(new Point(0,0),true,true);
                c.PolyLineTo(new[]{new Point(w,0),new Point(w,h-b),new Point(w-b,h),new Point(0,h)},true,false);
            }
            outline.Freeze();Clip=outline;
        }
    }
}
