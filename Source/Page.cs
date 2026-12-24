using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

namespace CertGenLite
{
    // One coordinate system in source pixels for the editor and every export.
    class Page
    {
        public BitmapSource Background;
        public int Width,Height;
        public double Dpi=300;
        public int Pages=1;
        public Page(int width,int height)
        {
            if(width<1 || height<1 || width>16000 || height>16000 || (long)width*height>50000000)
                throw new InvalidDataException("Допустимый размер шаблона — до 50 Мп и 16 000 пикселей по стороне.");
            Width=width; Height=height;
        }
        public static async Task<Page> Read(string path)
        {
            if(path=="") return Example();
            if(Path.GetExtension(path).ToLowerInvariant()==".pdf")
            {
                using(var file=File.OpenRead(path))
                using(var source=file.AsRandomAccessStream())
                {
                var pdf=await PdfDocument.LoadFromStreamAsync(source);
                using(var sheet=pdf.GetPage(0))
                using(var buffer=new InMemoryRandomAccessStream())
                {
                    var size=sheet.Size;
                    double factor=Math.Min(300.0/96,Math.Min(8000/Math.Max(size.Width,size.Height),Math.Sqrt(32000000/(size.Width*size.Height))));
                    var page=new Page((int)Math.Round(size.Width*factor),(int)Math.Round(size.Height*factor));
                    page.Dpi=factor*96; page.Pages=(int)pdf.PageCount;
                    var options=new PdfPageRenderOptions{DestinationWidth=(uint)page.Width,DestinationHeight=(uint)page.Height};
                    await sheet.RenderToStreamAsync(buffer,options);
                    buffer.Seek(0);
                    using(var s=buffer.AsStreamForRead()) page.Background=Decode(s);
                    return page;
                }
                }
            }
            using(var s=File.OpenRead(path))
            {
                var b=Decode(s);
                var p=new Page(b.PixelWidth,b.PixelHeight){Background=b};
                if(b.DpiX>=36 && b.DpiX<=2400) p.Dpi=b.DpiX;
                return p;
            }
        }
        static BitmapSource Decode(Stream stream)
        {
            var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.None);
            var first=decoder.Frames[0];
            new Page(first.PixelWidth,first.PixelHeight);
            var copy=new WriteableBitmap(first);
            copy.Freeze(); return copy;
        }
        public static SolidColorBrush Ink(string hex)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }
        static readonly CultureInfo Culture=CultureInfo.GetCultureInfo("ru-RU");
        static FormattedText Text(string text,string family,double em,Brush color,bool bold=false,bool italic=false)
        {
            var face=new Typeface(new FontFamily(family),italic?FontStyles.Italic:FontStyles.Normal,
                bold?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal);
            return new FormattedText(text,Culture,FlowDirection.LeftToRight,face,Math.Max(.1,Math.Min(3500,em)),color,1.0);
        }
        static BitmapSource sample;
        public static Page Example()
        {
            var p=new Page(2970,2100){Dpi=254};
            if(sample==null)
            {
                var v=new DrawingVisual();
                using(var d=v.RenderOpen())
                {
                    d.PushTransform(new ScaleTransform(2.1,2.1));
                    double w=2970/2.1,mid=w/2;
                    var dark=Ink("#183D49"); var teal=Ink("#146F66"); var gold=Ink("#B48B45"); var pale=Ink("#E3F0EA");
                    d.DrawRectangle(Ink("#FFFEF9"),null,new Rect(0,0,w,1000));
                    d.PushClip(new RectangleGeometry(new Rect(0,0,w,1000)));
                    for(int i=0;i<2;i++)
                    {
                        if(i==1)d.PushTransform(new RotateTransform(180,mid,500));
                        d.DrawGeometry(teal,null,Geometry.Parse("M0,0 L328,0 Q85,76 0,310 Z"));
                        d.DrawGeometry(dark,null,Geometry.Parse("M0,0 L240,0 Q72,56 0,224 Z"));
                        for(int k=0;k<14;k++)
                        {
                            int z=265+k*14;
                            d.DrawGeometry(null,new Pen(k==5?gold:Ink("#8CBAAC"),k==5?3:1),
                              Geometry.Parse("M0,"+z+" Q78,"+(76+k*7)+" "+(z+34)+",0"));
                        }
                        if(i==1)d.Pop();
                    }
                    d.Pop();
                    d.DrawRectangle(null,new Pen(gold,2),new Rect(43,43,w-86,914));
                    d.DrawRectangle(null,new Pen(gold,.9),new Rect(52,52,w-104,896));
                    Action<string,double,double,Brush,string,bool> label=(s,y,em,c,font,bold)=>{
                        var t=Text(s,font,em,c,bold); d.DrawText(t,new Point(mid-t.Width/2,y-t.Height/2));
                    };
                    label("А  К  А  Д  Е  М  И  Я     /     Ф  О  Р  М  А",146,21,teal,"Segoe UI",true);
                    label("СЕРТИФИКАТ",245,95,dark,"Georgia",false);
                    label("П О Д Т В Е Р Ж Д А Е Т ,   Ч Т О",345,18,gold,"Segoe UI",true);
                    d.DrawLine(new Pen(gold,1.4),new Point(302,491),new Point(w-302,491));
                    label("успешно завершил(а) курс",520,24,dark,"Segoe UI",false);
                    foreach(var x in new[]{w*.25,w*.75})
                    {
                        d.DrawLine(new Pen(gold,1.5),new Point(x-152,796),new Point(x+152,796));
                        var t=Text(x<mid?"Д А Т А   В Ы Д А Ч И":"Р Е Г И С Т Р А Ц И Я", "Segoe UI",17,teal,true);
                        d.DrawText(t,new Point(x-t.Width/2,814));
                    }
                    var center=new Point(mid,782);
                    for(int k=0;k<36;k++)
                    {
                        d.PushTransform(new RotateTransform(k*10,mid,782));
                        d.DrawEllipse(null,new Pen(gold,1.3),center,64,91); d.Pop();
                    }
                    d.DrawEllipse(dark,new Pen(gold,3),center,65,65);
                    d.DrawEllipse(null,new Pen(gold,1.2),center,55,55);
                    d.PushTransform(new TranslateTransform(mid,782));
                    d.DrawGeometry(pale,null,Geometry.Parse("M0,-39 L9,-9 35,0 9,9 0,39 -9,9 -35,0 -9,-9 Z"));
                    d.DrawEllipse(gold,null,new Point(),6,6); d.Pop(); d.Pop();
                }
                sample=p.Raster(v);
            }
            p.Background=sample; return p;
        }
        public Rect Box(Field f) { return new Rect(f.X*Width,f.Y*Height,f.W*Width,f.H*Height); }
        public void Paint(DrawingContext d,Layout layout,Table table,int row)
        {
            var paper=new Rect(0,0,Width,Height);
            d.DrawRectangle(Brushes.White,null,paper);
            d.DrawImage(Background,paper);
            foreach(var f in layout.Fields)
            {
                var s=table.Fill(f.Pattern,row);
                if(string.IsNullOrEmpty(s)) continue;
                var box=Box(f);
                double em=f.Size*Height;
                var color=Ink(f.Color);
                Func<double,FormattedText> shape=size=>{
                    var t=Text(s,f.Font,size,color,f.Bold,f.Italic);
                    if(f.Wrap) t.MaxTextWidth=box.Width;
                    if(f.Underline)t.SetTextDecorations(TextDecorations.Underline);
                    return t;
                };
                var text=shape(em);
                if(f.Fit && (text.Width>box.Width || text.Height>box.Height))
                {
                    double low=.1,high=em;
                    for(int i=0;i<14;i++)
                    {
                        var test=shape((low+high)/2);
                        if(test.Width<=box.Width && test.Height<=box.Height)low=(low+high)/2;
                        else high=(low+high)/2;
                    }
                    text=shape(low);
                }
                double x=box.X;
                if(f.Wrap || text.Width>0)
                {
                    text.MaxTextWidth=f.Wrap?box.Width:Math.Max(box.Width,text.WidthIncludingTrailingWhitespace+1);
                    text.TextAlignment=f.Align==0?TextAlignment.Left:f.Align==1?TextAlignment.Center:TextAlignment.Right;
                    x-=(text.MaxTextWidth-box.Width)*f.Align/2;
                }
                d.PushClip(new RectangleGeometry(box)); d.PushOpacity(f.Opacity);
                d.DrawText(text,new Point(x,box.Y+(box.Height-text.Height)/2));
                d.Pop(); d.Pop();
            }
        }
        BitmapSource Raster(Visual visual)
        {
            var target=new RenderTargetBitmap(Width,Height,96,96,PixelFormats.Pbgra32);
            target.Render(visual); target.Freeze(); return target;
        }
        public BitmapSource Render(Layout layout,Table table,int row)
        {
            var visual=new DrawingVisual();
            using(var d=visual.RenderOpen()) Paint(d,layout,table,row);
            return Raster(visual);
        }
    }
}
