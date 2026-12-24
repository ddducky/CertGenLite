using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace CertGenLite
{
    class EditorCanvas : FrameworkElement
    {
        public Page Paper;
        public Layout Layout;
        public Table Table;
        public int Row, Selected=-1;
        public bool Frames=true;
        public Action<int> SelectField;
        public Action Changed;
        public Action Edit;
        Point anchor;
        Rect original;
        int handle;
        double Scale { get {return ActualWidth/Paper.Width;} }
        public EditorCanvas()
        {
            Focusable=true;
            RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
        }
        Rect Bounds(int index)
        {
            var b=Paper.Box(Layout.Fields[index]); b.Scale(Scale,Scale); return b;
        }
        static Point[] Handles(Rect r)
        {
            double x=r.X+r.Width/2, y=r.Y+r.Height/2;
            return new[]{r.TopLeft,new Point(x,r.Top),r.TopRight,new Point(r.Right,y),
                r.BottomRight,new Point(x,r.Bottom),r.BottomLeft,new Point(r.Left,y)};
        }
        protected override void OnRender(DrawingContext dc)
        {
            if(Paper==null || Scale<=0) return;
            dc.PushTransform(new ScaleTransform(Scale,Scale));
            Paper.Paint(dc,Layout,Table,Row);
            dc.Pop();
            if(!Frames)return;
            var blue=Page.Ink("#245CE5");
            var dashed=new Pen(Page.Ink("#80748499"),1){DashStyle=DashStyles.Dash};
            var solid=new Pen(blue,1.5);
            for(int i=0;i<Layout.Fields.Count;i++)
                if(i!=Selected) dc.DrawRectangle(null,dashed,Bounds(i));
            if(Selected<0 || Selected>=Layout.Fields.Count)return;
            var rect=Bounds(Selected);
            dc.DrawRectangle(Page.Ink("#07245CE5"),solid,rect);
            foreach(var p in Handles(rect))dc.DrawRoundedRectangle(Brushes.White,solid,new Rect(p.X-4,p.Y-4,8,8),1.5,1.5);
        }
        int Hit(Point pt,out int part)
        {
            part=-1;
            if(!Frames)return -1;
            if(Selected>=0 && Selected<Layout.Fields.Count)
            {
                var r=Bounds(Selected); var corners=Handles(r);
                for(int i=0;i<8;i++)if((corners[i]-pt).Length<=6){part=i;return Selected;}
                if(r.Contains(pt))return Selected;
            }
            for(int i=Layout.Fields.Count-1;i>=0;i--)if(Bounds(i).Contains(pt))return i;
            return -1;
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if(!Frames)return;
            Focus();
            anchor=e.GetPosition(this);
            int i=Hit(anchor,out handle);
            SelectField(i);
            if(i<0)return;
            if(e.ClickCount==2){Edit();return;}
            original=Bounds(i); CaptureMouse(); e.Handled=true;
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if(IsMouseCaptured)ReleaseMouseCapture();
        }
        static double Clamp(double x,double min,double max){return Math.Max(min,Math.Min(max,x));}
        protected override void OnMouseMove(MouseEventArgs e)
        {
            var p=e.GetPosition(this);
            if(!IsMouseCaptured || Selected<0)
            {
                int part; int id=Hit(p,out part);
                Cursor=id<0?Cursors.Arrow:part<0?Cursors.SizeAll:
                    new[]{Cursors.SizeNWSE,Cursors.SizeNS,Cursors.SizeNESW,Cursors.SizeWE}[part%4];
                return;
            }
            var delta=p-anchor;
            var f=Layout.Fields[Selected];
            double w=ActualWidth,h=Paper.Height*Scale;
            if(handle<0)
            {
                double x=Clamp(original.X+delta.X,0,w-original.Width);
                double y=Clamp(original.Y+delta.Y,0,h-original.Height);
                if((Keyboard.Modifiers&ModifierKeys.Alt)==0 && Math.Abs(x+original.Width/2-w/2)<4)
                    x=(w-original.Width)/2;
                f.X=x/w; f.Y=y/h;
            }
            else
            {
                double l=original.Left,r=original.Right,t=original.Top,b=original.Bottom;
                double minW=Math.Min(22,original.Width),minH=Math.Min(12,original.Height);
                if(handle==0||handle>=6) l=Clamp(l+delta.X,0,r-minW);
                if(handle>=2&&handle<=4)r=Clamp(r+delta.X,l+minW,w);
                if(handle<=2)t=Clamp(t+delta.Y,0,b-minH);
                if(handle>=4&&handle<=6)b=Clamp(b+delta.Y,t+minH,h);
                f.X=l/w; f.Y=t/h; f.W=(r-l)/w; f.H=(b-t)/h;
            }
            InvalidateVisual(); Changed();
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if(!Frames || Selected<0 || IsMouseCaptured)return;
            var f=Layout.Fields[Selected];
            double step=(Keyboard.Modifiers&ModifierKeys.Shift)!=0?10:1;
            switch(e.Key)
            {
                case Key.Left:f.X=Clamp(f.X-step/Paper.Width,0,1-f.W);break;
                case Key.Right:f.X=Clamp(f.X+step/Paper.Width,0,1-f.W);break;
                case Key.Up:f.Y=Clamp(f.Y-step/Paper.Height,0,1-f.H);break;
                case Key.Down:f.Y=Clamp(f.Y+step/Paper.Height,0,1-f.H);break;
                default:return;
            }
            InvalidateVisual(); Changed();e.Handled=true;
        }
    }
}
