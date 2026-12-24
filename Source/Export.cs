using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CertGenLite
{
    static class Export
    {
        public static void Check(Layout l,Table t)
        {
            if(l.Fields.Count==0 || l.Fields.All(f=>string.IsNullOrWhiteSpace(f.Pattern)))
                throw new InvalidDataException("Добавьте хотя бы одно текстовое поле.");
            if(l.Copies<1 || l.Copies>999) throw new InvalidDataException("Укажите от 1 до 999 копий.");
            if(string.IsNullOrWhiteSpace(l.Folder)) throw new InvalidDataException("Выберите папку для сохранения.");
            string missing=t.Missing(l.Fields);
            if(missing!="") throw new InvalidDataException("В таблице нет столбцов: "+missing+". Исправьте текст полей.");
        }
        // The folder may already contain a previous batch. Only publish complete files.
        static void Save(string folder,string stem,string suffix,Action<Stream> write)
        {
            var temp=Path.Combine(folder,"."+Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using(var s=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    write(s);
                for(int i=1;;i++)
                {
                    var path=Path.Combine(folder,stem+(i==1?"":" ("+i+")")+suffix);
                    try { File.Move(temp,path); return; }
                    catch(IOException) { if(!File.Exists(path))throw; }
                }
            }
            finally { if(File.Exists(temp))File.Delete(temp); }
        }
        public static void Image(Stream output,BitmapSource src,double dpi,bool jpeg)
        {
            BitmapEncoder encoder=jpeg?(BitmapEncoder)new JpegBitmapEncoder{QualityLevel=97}:new PngBitmapEncoder();
            var rgb=new FormatConvertedBitmap(src,PixelFormats.Bgr24,null,0);
            int stride=3*src.PixelWidth;
            var bytes=new byte[stride*src.PixelHeight];
            rgb.CopyPixels(bytes,stride,0);
            var adjusted=BitmapSource.Create(src.PixelWidth,src.PixelHeight,dpi,dpi,PixelFormats.Bgr24,null,bytes,stride);
            encoder.Frames.Add(BitmapFrame.Create(adjusted));
            encoder.Save(output);
        }
        public static void Run(Layout l,Table t,Page p,CancellationToken cancel,Action<int> progress)
        {
            Check(l,t);
            Directory.CreateDirectory(l.Folder);
            int done=0;
            if(l.Format==3)
            {
                Save(l.Folder,"Сертификаты",".pdf",s=>{
                    var pdf=new Pdf(s,p);
                    for(int i=0;i<t.Rows.Count;i++)
                    {
                        cancel.ThrowIfCancellationRequested();
                        pdf.Add(p.Render(l,t,i),l.Copies);
                        done+=l.Copies; progress(done);
                    }
                    cancel.ThrowIfCancellationRequested(); pdf.Finish();
                });
                return;
            }
            for(int i=0;i<t.Rows.Count;i++)
            {
                cancel.ThrowIfCancellationRequested();
                var src=p.Render(l,t,i);
                var name=t.Names.Length==0?"":t.Rows[i][0];
                name=new string(name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c).Take(65).ToArray()).Trim(' ','.');
                string stem="Сертификат_"+(i+1).ToString("D4")+(name==""?"":"_"+name);
                using(var data=new MemoryStream())
                {
                    if(l.Format==2)
                    {
                        var pdf=new Pdf(data,p); pdf.Add(src,1); pdf.Finish();
                    }
                    else Image(data,src,p.Dpi,l.Format==1);
                    for(int j=1;j<=l.Copies;j++)
                    {
                        cancel.ThrowIfCancellationRequested();
                        string id=stem+(l.Copies>1?"_"+j.ToString("D2"):"");
                        Save(l.Folder,id,new[]{".png",".jpg",".pdf"}[l.Format],s=>data.WriteTo(s));
                        progress(++done);
                    }
                }
            }
        }
    }

    // PDF 1.4 with a lossless RGB XObject for each record. Copies share the image.
    sealed class Pdf
    {
        readonly Stream output;
        readonly Page paper;
        readonly List<long> offsets=new List<long>{0,0,0};
        readonly List<int> pages=new List<int>();
        public Pdf(Stream s,Page page)
        {
            output=s; paper=page; Write("%PDF-1.4\n%"); output.Write(new byte[]{224,225,226,227,10},0,5);
        }
        void Write(string text)
        {
            var bytes=Encoding.ASCII.GetBytes(text); output.Write(bytes,0,bytes.Length);
        }
        int Begin(int id=0)
        {
            if(id==0){id=offsets.Count; offsets.Add(0);}
            offsets[id]=output.Position; Write(id+" 0 obj\n"); return id;
        }
        static string Number(double n) { return n.ToString("0.####",CultureInfo.InvariantCulture); }
        public void Add(BitmapSource src,int copies)
        {
            string w=Number(72*paper.Width/paper.Dpi), h=Number(72*paper.Height/paper.Dpi);
            int img=Begin();
            Write("<< /Type /XObject /Subtype /Image /ColorSpace /DeviceRGB /BitsPerComponent 8 /Width "+paper.Width+
                " /Height "+paper.Height+" /Filter /FlateDecode /Length "+(img+1)+" 0 R >>\nstream\n");
            long pos=output.Position;
            var rgb=new FormatConvertedBitmap(src,PixelFormats.Rgb24,null,0);
            int stride=3*paper.Width;
            var block=new byte[stride*64];
            uint a=1,b=0;
            output.WriteByte(0x78); output.WriteByte(0x01);
            using(var zip=new DeflateStream(output,CompressionLevel.Fastest,true))
            {
                for(int y=0;y<paper.Height;y+=64)
                {
                    int rows=Math.Min(64,paper.Height-y);
                    rgb.CopyPixels(new System.Windows.Int32Rect(0,y,paper.Width,rows),block,stride,0);
                    int n=rows*stride;
                    for(int j=0;j<n;)
                    {
                        int end=Math.Min(n,j+5552);
                        while(j<end) { a+=block[j++]; b+=a; }
                        a%=65521; b%=65521;
                    }
                    zip.Write(block,0,n);
                }
            }
            output.WriteByte((byte)(b>>8)); output.WriteByte((byte)b);
            output.WriteByte((byte)(a>>8)); output.WriteByte((byte)a);
            long count=output.Position-pos;
            Write("\nendstream\nendobj\n"); Begin(); Write(count+"\nendobj\n");
            string draw="q "+w+" 0 0 "+h+" 0 0 cm /Pic Do Q\n";
            int content=Begin(); Write("<< /Length "+draw.Length+" >>\nstream\n"+draw+"endstream\nendobj\n");
            for(int j=0;j<copies;j++)
            {
                pages.Add(Begin());
                Write("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 "+w+" "+h+"] /Resources << /XObject << /Pic "+img+
                    " 0 R >> >> /Contents "+content+" 0 R >>\nendobj\n");
            }
        }
        public void Finish()
        {
            Begin(1); Write("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
            Begin(2); Write("<< /Type /Pages /Count "+pages.Count+" /Kids [");
            foreach(var p in pages)Write(p+" 0 R ");
            Write("] >>\nendobj\n");
            long xref=output.Position;
            if(xref>9999999999L)throw new IOException("Общий PDF слишком большой. Экспортируйте отдельными файлами.");
            Write("xref\n0 "+offsets.Count+"\n0000000000 65535 f \n");
            foreach(long off in offsets.Skip(1))Write(off.ToString("D10",CultureInfo.InvariantCulture)+" 00000 n \n");
            Write("trailer\n<< /Size "+offsets.Count+" /Root 1 0 R >>\nstartxref\n"+xref+"\n%%EOF\n");
        }
    }
}
