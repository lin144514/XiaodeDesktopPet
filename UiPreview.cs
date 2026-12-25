using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
namespace Xiaode {
    static class UiPreview {
        public static void Run(){
            var app=new Application();app.ShutdownMode=ShutdownMode.OnExplicitShutdown;

            var tools=new ToolsWindow(x=>{},true);
            tools.DemoTest();

            Capture(tools,"preview-tools.png",498,692);
            var custom=new ToolsWindow(x=>{},true);custom.DemoCustom();Capture(custom,"preview-focus-custom.png",498,692);custom.Shutdown();
            var pet=new PetWindow();pet.Show();pet.UpdateLayout();
            pet.Dispatcher.Invoke(new Action(()=>{}),System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            pet.DemoTest();tools.Shutdown();app.Shutdown();
        }
        public static void Scene(Window pet,Window chat,Window bubble){
            var scene=new DrawingVisual();
            using(var dc=scene.RenderOpen()){
                dc.DrawRectangle(new LinearGradientBrush(Ui.Ink("#515878").Color,Ui.Ink("#23293D").Color,55),null,new Rect(0,0,500,552));
                Draw(dc,bubble,250,300-pet.Height/2-bubble.ActualHeight+9);
                Draw(dc,pet,250,300-pet.Height/2);
                Draw(dc,chat,250,300+pet.Height/2-9);
            }
            Save(scene,"preview-chat.png",500,552);
            var synthetic=new RenderTargetBitmap(500,552,96,96,PixelFormats.Pbgra32);
            synthetic.Render(scene);
            var review=new PictureReview(new ApiConfig{Endpoint="https://example.org/v1",Model="演示视觉模型"},synthetic);
            review.TestCrop();
            Capture(review,"preview-picture.png",770,592);
        }
        static void Draw(DrawingContext dc,Window w,double center,double y){
            var child=(FrameworkElement)w.Content;
            child.RenderTransform=Transform.Identity;
            var snapshot=new RenderTargetBitmap((int)Math.Ceiling(child.ActualWidth),(int)Math.Ceiling(child.ActualHeight),96,96,PixelFormats.Pbgra32);
            snapshot.Render(child);
            dc.DrawImage(snapshot,new Rect(center-child.ActualWidth/2,y,child.ActualWidth,child.ActualHeight));
        }
        internal static void Capture(Window window,string name,int width,int height){
            var root=(FrameworkElement)window.Content;
            window.Content=null;
            var wrapper=new Border{Background=Ui.Bg,Child=root};
            TextBlock.SetFontFamily(wrapper,window.FontFamily);
            wrapper.Measure(new Size(width,height));wrapper.Arrange(new Rect(0,0,width,height));wrapper.UpdateLayout();
            Save(wrapper,name,width,height);
        }
        public static void Menu(ContextMenu menu){
            Save(menu,"preview-menu.png",(int)Math.Ceiling(menu.ActualWidth),(int)Math.Ceiling(menu.ActualHeight));
        }
        public static void Tray(System.Windows.Forms.ContextMenuStrip strip){
            strip.Show(20,20);strip.PerformLayout();
            using(var bitmap=new System.Drawing.Bitmap(strip.Width,strip.Height)){
                strip.DrawToBitmap(bitmap,new System.Drawing.Rectangle(0,0,strip.Width,strip.Height));
                bitmap.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview-tray.png"),System.Drawing.Imaging.ImageFormat.Png);
            }
            strip.Close();
        }
        internal static void Save(Visual wrapper,string name,int width,int height){
            RenderTargetBitmap b=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);b.Render(wrapper);
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(b));using(var f=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name)))enc.Save(f);
        }
    }
}
