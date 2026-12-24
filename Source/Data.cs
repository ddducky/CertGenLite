using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace CertGenLite
{
    public class Field
    {
        public string Pattern = "", Font = "Segoe UI", Color = "#173656";
        // Positions and font height are relative to the original page.
        public double X = .12, Y = .43, W = .76, H = .095, Size = .051, Opacity = 1;
        public bool Bold, Italic, Underline, Wrap, Fit = true;
        public int Align = 1;
        public Field Clone() { return (Field)MemberwiseClone(); }
    }

    public class Layout
    {
        public string Template = "", DataFile = "", Folder = "";
        public int Copies = 1, Format;
        public bool Demo = true, Headers = true;
        public List<Field> Fields = new List<Field>();
        public static Layout Example()
        {
            var p = new Layout();
            p.Fields.Add(new Field { Pattern="{ФИО}", Font="Georgia", Color="#183D49", Y=.376, H=.11, Size=.069 });
            p.Fields.Add(new Field { Pattern="{Курс}", Color="#146F66", Bold=true, Y=.543, H=.095, Size=.038, Wrap=true });
            p.Fields.Add(new Field { Pattern="{Дата}", Color="#183D49", X=.11, Y=.731, W=.28, H=.057, Size=.029 });
            p.Fields.Add(new Field { Pattern="№ {Номер}", Color="#183D49", X=.61, Y=.731, W=.28, H=.057, Size=.029 });
            return p;
        }
    }

    public class Table
    {
        public string[] Names = new string[0];
        public List<string[]> Rows = new List<string[]> {new string[0]};
        static readonly Regex Token = new Regex(@"\{([^{}]+)\}");
        public string Fill(string text,int row)
        {
            return Token.Replace(text, m => {
                int i = Array.IndexOf(Names, m.Groups[1].Value);
                return i < 0 ? m.Value : Rows[row][i];
            });
        }
        public string Missing(IEnumerable<Field> fields)
        {
            return string.Join(", ", fields.SelectMany(f=>Token.Matches(f.Pattern).Cast<Match>())
                .Select(m=>m.Groups[1].Value).Distinct().Except(Names));
        }
        public static Table Example()
        {
            return new Table { Names=new[]{"ФИО","Курс","Дата","Номер"}, Rows=new List<string[]>{
                new[]{"Анна Соколова","Основы графического дизайна","24.12.2026","CG-001"},
                new[]{"Алексей Воронцов","Композиция и типографика","24.12.2026","CG-002"},
                new[]{"Екатерина Александровна Миронова","Проектирование пользовательских интерфейсов","25.12.2026","CG-003"}
            }};
        }
        public static Table Load(string file, bool headers)
        {
            if (new FileInfo(file).Length > 64000000) throw new InvalidDataException("Таблица больше 64 МБ.");
            string ext=Path.GetExtension(file).ToLowerInvariant();
            List<string[]> raw = ext==".xlsx" || ext==".xlsm" ? Excel(file) : Csv(file);
            raw.RemoveAll(r=>r.All(string.IsNullOrWhiteSpace));
            if(raw.Count <= (headers?1:0)) throw new InvalidDataException("В таблице нет записей. Проверьте первую строку и первый лист.");
            int n=raw.Max(r=>r.Length);
            if(n>256 || (long)n*raw.Count>3000000) throw new InvalidDataException("Лимит таблицы — 256 столбцов и 3 млн ячеек.");
            var t=new Table { Names=new string[n], Rows=new List<string[]>() };
            for(int i=0;i<n;i++)
            {
                string key=headers && i<raw[0].Length ? raw[0][i].Trim().Replace('{','(').Replace('}',')') : "";
                if(key=="") key="Столбец "+(i+1);
                string name=key;
                for(int j=2;t.Names.Contains(name);j++) name=key+" ("+j+")";
                t.Names[i]=name;
            }
            foreach(var r in raw.Skip(headers?1:0))
            {
                var a=new string[n];
                for(int i=0;i<n;i++) a[i]=i<r.Length?r[i]??"":"";
                t.Rows.Add(a);
            }
            return t;
        }

        static List<string[]> Csv(string file)
        {
            string s;
            using(var reader=new StreamReader(file,new UTF8Encoding(false,true),true))
            {
                try { s=reader.ReadToEnd(); }
                catch(DecoderFallbackException) { s=File.ReadAllText(file,Encoding.GetEncoding(1251)); }
            }
            s=s.Replace("\r\n","\n").Replace('\r','\n').TrimStart('\n');
            char sep=';';
            if(s.StartsWith("sep=",StringComparison.OrdinalIgnoreCase) && s.Length>5 && s[5]=='\n')
                { sep=s[4]; s=s.Substring(6); }
            else
            {
                bool inside=false;
                var count=new Dictionary<char,int>{{';',0},{'\t',0},{',',0}};
                foreach(char c in s)
                {
                    if(c=='"') inside=!inside;
                    if(!inside && c=='\n') break;
                    if(!inside && count.ContainsKey(c)) count[c]++;
                }
                sep=count.OrderByDescending(x=>x.Value).First().Key;
            }
            var list=new List<string[]>(); var row=new List<string>();
            var value=new StringBuilder(); bool quoted=false;
            for(int i=0;i<=s.Length;i++)
            {
                char c=i==s.Length?'\n':s[i];
                if(c=='"' && (quoted || value.Length==0))
                {
                    if(quoted && i+1<s.Length && s[i+1]=='"') { value.Append('"'); i++; }
                    else quoted=!quoted;
                }
                else if(!quoted && (c==sep || c=='\n'))
                {
                    row.Add(value.ToString()); value.Clear();
                    if(row.Count>256) throw new InvalidDataException("Слишком много столбцов.");
                    if(c=='\n') { list.Add(row.ToArray()); row.Clear(); }
                }
                else value.Append(c);
            }
            if(quoted) throw new InvalidDataException("Проверьте закрывающие кавычки в CSV.");
            return list;
        }

        static XElement Part(ZipArchive z,string path)
        {
            var e=z.GetEntry(path);
            if(e==null || e.Length>96000000) throw new InvalidDataException("Лист Excel повреждён или слишком велик. Попробуйте сохранить в CSV.");
            using(var s=e.Open())
            using(var reader=XmlReader.Create(s,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=96000000}))
                return XElement.Load(reader);
        }
        static string RichText(XElement node,XNamespace ns)
        {
            return string.Concat(node.Descendants(ns+"t").Where(t=>t.Parent.Name.LocalName!="rPh").Select(t=>t.Value));
        }
        static List<string[]> Excel(string file)
        {
            using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
            using(var z=new ZipArchive(stream,ZipArchiveMode.Read))
            {
                var book=Part(z,"xl/workbook.xml");
                XNamespace ns=book.Name.Namespace;
                var sheet=book.Descendants(ns+"sheet").First();
                string id=sheet.Attributes().First(a=>a.Name.LocalName=="id").Value;
                var rel=Part(z,"xl/_rels/workbook.xml.rels").Elements().First(x=>(string)x.Attribute("Id")==id);
                string path=new Uri(new Uri("http://local/xl/workbook.xml"),(string)rel.Attribute("Target")).AbsolutePath.TrimStart('/');
                var strings=new List<string>();
                if(z.GetEntry("xl/sharedStrings.xml")!=null)
                    strings=Part(z,"xl/sharedStrings.xml").Elements(ns+"si").Select(x=>RichText(x,ns)).ToList();
                var formats=new List<string>();
                if(z.GetEntry("xl/styles.xml")!=null)
                {
                    var styles=Part(z,"xl/styles.xml");
                    var custom=styles.Descendants(ns+"numFmt").ToDictionary(x=>(int)x.Attribute("numFmtId"),x=>(string)x.Attribute("formatCode"));
                    foreach(var xf in (styles.Element(ns+"cellXfs")??new XElement("empty")).Elements(ns+"xf"))
                    {
                        int f=(int?)xf.Attribute("numFmtId")??0;
                        string code;
                        if(!custom.TryGetValue(f,out code)) code=f>=14 && f<=17?"dd.mm.yyyy":f==22?"dd.mm.yyyy hh:mm":f>=18 && f<=21?"hh:mm:ss":"";
                        formats.Add(Regex.Replace(code,@"\[[^]]*\]|""[^""]*""","").ToLowerInvariant());
                    }
                }
                bool epoch=(bool?)book.Element(ns+"workbookPr")?.Attribute("date1904")??false;
                var result=new List<string[]>();
                foreach(var row in Part(z,path).Descendants(ns+"row"))
                {
                    var values=new List<string>();
                    foreach(var c in row.Elements(ns+"c"))
                    {
                        string r=(string)c.Attribute("r")??"";
                        int col=0;
                        foreach(char ch in r.TakeWhile(char.IsLetter)) col=checked(col*26+ch-'A'+1);
                        if(col==0) col=values.Count+1;
                        string type=(string)c.Attribute("t");
                        string v=(string)c.Element(ns+"v")??"";
                        if(type=="inlineStr") v=RichText(c,ns);
                        else if(type=="s" && v!="") v=strings[int.Parse(v)];
                        else if(type=="b") v=v=="1"?"Да":"Нет";
                        else if(type=="e" || (c.Element(ns+"f")!=null && c.Element(ns+"v")==null))
                            throw new InvalidDataException("Ошибка или нет результата формулы в "+r+". Пересчитайте и сохраните книгу.");
                        else if(type==null || type=="n")
                        {
                            int style=(int?)c.Attribute("s")??0;
                            string fmt=style<formats.Count?formats[style]:"";
                            double num;
                            if(double.TryParse(v,NumberStyles.Float,CultureInfo.InvariantCulture,out num))
                            {
                                if(Regex.IsMatch(fmt,"[dyh]") && num>=0 && num<2957000)
                                    v=DateTime.FromOADate(num+(epoch?1462:0)).ToString(fmt.Contains("h")?(fmt.Contains("d")?"dd.MM.yyyy HH:mm":"HH:mm:ss"):"dd.MM.yyyy",CultureInfo.InvariantCulture);
                                else if(Regex.IsMatch(fmt,"^0{2,24}$")) v=num.ToString(fmt,CultureInfo.InvariantCulture);
                            }
                        }
                        if(v=="") continue;
                        if(col>256) throw new InvalidDataException("Слишком много столбцов на листе.");
                        while(values.Count<col) values.Add("");
                        values[col-1]=v;
                    }
                    if(values.Count>0) result.Add(values.ToArray());
                }
                return result;
            }
        }
    }
}
