using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Xiaode {
    // Poses are fractional indices into the approved atlas rows, interpolated by
    // the existing six-frame optical flow. Only the overlay draws new elements.
    sealed class AccentLayer:FrameworkElement {
        static readonly Geometry Spark=Geometry.Parse("M0,-9 Q1,-1 7,0 Q1,1 0,9 Q-1,1 -7,0 Q-1,-1 0,-9Z");
        static readonly Geometry Heart=Geometry.Parse("M0,7 C-16,-3 -5,-11 0,-5 C5,-11 16,-3 0,7Z");
        static readonly Geometry Zed=Geometry.Parse("M-4,-5 L4,-5 4,-3 -1,3 4,3 4,5 -4,5 -4,3 1,-3 -4,-3 Z");
        static readonly Geometry Ray=Geometry.Parse("M-1,0 L-2,-10 Q0,-13 2,-10 L1,0 Z");
        static readonly Brush rose=Ui.Ink("#FF9BB5");
        int id;
        double time;
        public void Set(int kind,double t){
            if(kind==0&&id==0)return;
            id=kind;time=t;InvalidateVisual();
        }
        static void Shape(DrawingContext dc,Geometry geometry,Brush color,double x,double y,double size,double angle,double opacity){
            if(size<=0||opacity<=0)return;
            dc.PushOpacity(Math.Min(1,opacity));
            dc.PushTransform(new TranslateTransform(x,y));
            dc.PushTransform(new RotateTransform(angle));
            dc.PushTransform(new ScaleTransform(size,size));
            dc.DrawGeometry(color,new Pen(Ui.Bg,1.1),geometry);
            dc.Pop();dc.Pop();dc.Pop();dc.Pop();
        }
        protected override void OnRender(DrawingContext dc){
            if(id==0)return;
            dc.PushTransform(new ScaleTransform(ActualWidth/192,ActualHeight/208));
            for(int i=0;i<3;i++){
                double u=(time-.10-.16*i)/.48;
                if(u<=0||u>=1)continue;
                double fade=Math.Sin(Math.PI*u);
                switch(id){
                    case 11:
                        Shape(dc,Spark,Ui.Gold,i==1?28:164,68-i*12-18*u,.8*fade,u*80,fade);break;
                    case 12:
                        Shape(dc,Zed,Ui.Accent,143+i*6+13*u,78-58*u, .7+.52*u,-16,fade);break;
                    case 13:
                        Shape(dc,Heart,rose,150+10*i+6*Math.Sin(u*5),97-u*63-i*6,fade*(1.1-i*.15),-10+20*u,fade);break;
                    case 14:
                        Shape(dc,Spark,i==1?Ui.Accent:Ui.Gold,i==1?25:162,148-88*u-12*i,fade*1.1,120*u,fade);break;
                    case 15:
                        Shape(dc,Ray,Ui.Gold,144+8*i,38+6*i,fade*1.2,23+22*i,fade);break;
                    case 16:
                        for(int side=-1;side<=1;side+=2)
                            Shape(dc,Spark,Ui.Accent,96+side*(38+36*u),185-25*Math.Sin(Math.PI*u),fade*.68,60*u,fade);
                        break;
                }
            }
            dc.Pop();
        }
    }

    sealed partial class PetWindow {
        readonly AccentLayer accents=new AccentLayer{IsHitTestVisible=false};
        static Trick Track(int id){return Array.Find(Trick.All,m=>m.Id==id);}
        void MoveSet(int id){Act(id,Track(id).Duration);}
        // Each pair is elapsed fraction and keyframe number. Ease into the holds.
        static readonly double[][] paths={
            new double[]{0,1,.16,2.6,.34,2.6,.59,-2.7,.73,-2.7,.93,0,1,0},
            new double[]{0,0,.25,3.5,.37,2.6,.54,4,.74,4,.88,2.2,1,0},
            new double[]{0,0,.26,3,.38,3.6,.52,2.5,.67,3.7,.81,3,1,0},
            new double[]{0,0,.17,2,.36,4,.46,4,.68,2,.93,4,1,4},
            new double[]{0,0,.31,3,.55,3,.71,1.4,.78,2.3,1,0},
            new double[]{0,0,.26,3.1,.5,3.1,.78,1,1,0}
        };
        static readonly int[] sourceRows={9,5,6,4,8,5};
        static int Sample(int index,double t){
            var path=paths[index];int k=2;
            while(k<path.Length-2&&t>path[k])k+=2;
            double u=Anchor.Fit((t-path[k-2])/(path[k]-path[k-2]),0,1);
            if(index!=3)u=u*u*(3-2*u);
            double pose=path[k-1]+(path[k+1]-path[k-1])*u;
            return ((int)Math.Round(pose*Atlas.Factor)+96)%96;
        }
        void RenderMove(int id,double t){
            int index=id-11;
            Display(sourceRows[index],Sample(index,t));
            accents.Set(id,t);
        }
        internal static void VerifyMoves(){
            for(int i=0;i<paths.Length;i++){
                int max=sourceRows[i]==9?96:Atlas.Counts[sourceRows[i]]*Atlas.Factor;
                for(int f=0;f<=1000;f++)if(Sample(i,f/1000.0)>=max)throw new Exception("Motion bounds");
            }
        }
        void MotionSheet(){
            if(!Program.Demo)return;
            var sheet=new DrawingVisual();
            using(var dc=sheet.RenderOpen()){
                dc.DrawRectangle(Ui.Panel,null,new Rect(0,0,768,624));
                for(int i=0;i<6;i++)for(int j=0;j<6;j++){
                    RenderMove(i+11,(j+.5)/6);
                    UpdateLayout();
                    var bmp=new RenderTargetBitmap(192,208,96,96,PixelFormats.Pbgra32);
                    bmp.Render((Grid)Content);
                    dc.DrawImage(bmp,new Rect(128*j+16,104*i,96,104));
                }
            }
            UiPreview.Save(sheet,"preview-motions.png",768,624);
            SetRow(0,0);Display(0,0);
        }
    }
}

