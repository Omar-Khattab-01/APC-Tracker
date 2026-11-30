using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Net;
using System.Net.Sockets;
using System.Net.Http;
using System.Threading;

namespace CityApc {
// Small, dependency-free JSON codec for .NET Framework 4.x and PowerShell 7.
public static class Json {
 public static object Parse(string s) { var p=new Reader(s); object v=p.Value(0); p.Space(); if(p.I!=s.Length)throw new FormatException("Unexpected JSON content"); return v; }
 public static string Write(object o) {var b=new StringBuilder(); Emit(b,o); return b.ToString();}
 static void Emit(StringBuilder b,object o) {
  if(o==null){b.Append("null");return;} if(o is string){b.Append('"'); foreach(char c in (string)o){switch(c){case '"':b.Append("\\\"");break;case '\\':b.Append("\\\\");break;case '\n':b.Append("\\n");break;case '\r':b.Append("\\r");break;case '\t':b.Append("\\t");break;default:if(c<32)b.Append("\\u"+((int)c).ToString("x4"));else b.Append(c);break;}}b.Append('"');return;}
  if(o is bool){b.Append((bool)o?"true":"false");return;}
  var d=o as IDictionary; if(d!=null){b.Append('{');bool first=true;foreach(DictionaryEntry x in d){if(!first)b.Append(',');first=false;Emit(b,Convert.ToString(x.Key,CultureInfo.InvariantCulture));b.Append(':');Emit(b,x.Value);}b.Append('}');return;}
  var a=o as IEnumerable;if(a!=null){b.Append('[');bool first=true;foreach(object x in a){if(!first)b.Append(',');first=false;Emit(b,x);}b.Append(']');return;}
  if(o is float){float f=(float)o;if(Single.IsNaN(f)||Single.IsInfinity(f))throw new FormatException("Non-finite numeric field");b.Append(f.ToString("R",CultureInfo.InvariantCulture));return;}
  if(o is double){double number=(double)o;if(Double.IsNaN(number)||Double.IsInfinity(number))throw new FormatException("Non-finite numeric field");b.Append(number.ToString("R",CultureInfo.InvariantCulture));return;}
  b.Append(Convert.ToString(o,CultureInfo.InvariantCulture));
 }
 class Reader {
  string S; public int I;public Reader(string s){S=s;}
  public void Space(){while(I<S.Length && Char.IsWhiteSpace(S[I]))I++;}
  public object Value(int depth){if(depth>64)throw new FormatException("JSON nesting limit");Space();if(I>=S.Length)throw new FormatException("Truncated JSON");char c=S[I];if(c=='"')return Str();if(c=='{'||c=='['){I++;var d=new Dictionary<string,object>();var a=new List<object>();Space();char end=c=='{'?'}':']';if(I<S.Length&&S[I]==end){I++;return c=='{'?(object)d:a;}while(true){if(c=='{'){Space();string k=Str();Space();Expect(':');d[k]=Value(depth+1);}else a.Add(Value(depth+1));Space();if(I<S.Length&&S[I]==end){I++;return c=='{'?(object)d:a;}Expect(',');}}
   foreach(string w in new string[]{"true","false","null"})if(I+w.Length<=S.Length&&S.Substring(I,w.Length)==w){I+=w.Length;return w=="null"?null:(object)(w=="true");}
   int start=I;while(I<S.Length&&"-+0123456789.eE".IndexOf(S[I])>=0)I++;if(start==I)throw new FormatException("Invalid JSON token");string n=S.Substring(start,I-start);long l;double f;if(long.TryParse(n,NumberStyles.Integer,CultureInfo.InvariantCulture,out l))return l;if(double.TryParse(n,NumberStyles.Float,CultureInfo.InvariantCulture,out f)&&!Double.IsInfinity(f)&&!Double.IsNaN(f))return f;throw new FormatException("Invalid JSON number");
  }
  void Expect(char c){if(I>=S.Length||S[I++]!=c)throw new FormatException("Expected "+c);}
  string Str(){Expect('"');var b=new StringBuilder();while(I<S.Length){char c=S[I++];if(c=='"')return b.ToString();if(c=='\\'){if(I>=S.Length)break;c=S[I++];switch(c){case '"':case '\\':case '/':b.Append(c);break;case 'b':b.Append('\b');break;case 'f':b.Append('\f');break;case 'n':b.Append('\n');break;case 'r':b.Append('\r');break;case 't':b.Append('\t');break;case 'u':if(I+4>S.Length)throw new FormatException("Truncated escape");b.Append((char)Convert.ToInt32(S.Substring(I,4),16));I+=4;break;default:throw new FormatException("Invalid escape");}}else{if(c<32)throw new FormatException("Control character in JSON");b.Append(c);}}throw new FormatException("Unterminated string");}
 }
}
public static class Fields {
 public static object Get(object o,string name){var d=o as Dictionary<string,object>;if(d==null)return null;string key=name.Replace("_","").ToLowerInvariant();foreach(var p in d)if(p.Key.Replace("_","").ToLowerInvariant()==key)return p.Value;return null;}
 public static string S(object o){return o==null?null:Convert.ToString(o,CultureInfo.InvariantCulture);}
 public static string Str(object o,string n){return S(Get(o,n));}
 public static IEnumerable<object> Many(object o){var a=o as List<object>;if(a!=null)return a;return o==null?new object[0]:new object[]{o};}
 public static string Enum(object o,string[] names){if(o==null)return null;int i;if(Int32.TryParse(S(o),out i))return i>=0&&i<names.Length?names[i]:"UNKNOWN_"+i;return S(o);}
 public static string Utc(object seconds){if(seconds==null)return null;try{return new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(Convert.ToDouble(seconds,CultureInfo.InvariantCulture)).ToString("yyyy-MM-ddTHH:mm:ss.fffZ");}catch{throw new FormatException("Invalid feed timestamp");}}
}
public class Feed {
 public object Header;public List<Dictionary<string,object>> Rows=new List<Dictionary<string,object>>();public List<string> Deleted=new List<string>();public string Format;public bool Differential;
 public static readonly string[] Occupancy={"EMPTY","MANY_SEATS_AVAILABLE","FEW_SEATS_AVAILABLE","STANDING_ROOM_ONLY","CRUSHED_STANDING_ROOM_ONLY","FULL","NOT_ACCEPTING_PASSENGERS","NO_DATA_AVAILABLE","NOT_BOARDABLE"};
 public static readonly string[] Status={"INCOMING_AT","STOPPED_AT","IN_TRANSIT_TO"};
 public static Feed Decode(byte[] bytes){if(bytes.Length==0)throw new FormatException("Empty feed");if(bytes.Length>=3&&bytes[0]==239&&bytes[1]==187&&bytes[2]==191){byte[] clean=new byte[bytes.Length-3];Array.Copy(bytes,3,clean,0,clean.Length);bytes=clean;}int k=0;while(k<bytes.Length&&(bytes[k]==32||bytes[k]==10||bytes[k]==13||bytes[k]==9))k++;if(k>=bytes.Length)throw new FormatException("Empty feed");object root;string format;
  if(Regex.IsMatch(Encoding.UTF8.GetString(bytes,0,Math.Min(bytes.Length,1024)),@"^\s*\{\s*(?:""|})")){root=Json.Parse(Encoding.UTF8.GetString(bytes));format="JSON";}
  else if(Regex.IsMatch(Encoding.UTF8.GetString(bytes,0,Math.Min(bytes.Length,1024)),@"^\s*(?:\#[^\r\n]*[\r\n]+\s*)*(?:header|entity)\s*(?::\s*)?[{<]")){root=TextProto.Parse(Encoding.UTF8.GetString(bytes));format="protobuf text";}
  else{root=Wire.Message(bytes,0,bytes.Length,"FeedMessage",0);format="protobuf binary";}

  var f=new Feed();f.Header=Fields.Get(root,"header");f.Format=format;
  if(f.Header==null||String.IsNullOrEmpty(Fields.Str(f.Header,"gtfs_realtime_version")))throw new FormatException("Response is not a GTFS-Realtime FeedMessage (missing header/version)");
  object inc=Fields.Get(f.Header,"incrementality");string incr=Fields.Enum(inc,new string[]{"FULL_DATASET","DIFFERENTIAL"});if(incr!=null&&incr!="FULL_DATASET"&&incr!="DIFFERENTIAL")throw new FormatException("Unsupported feed incrementality");f.Differential=incr=="DIFFERENTIAL";
  foreach(object e in Fields.Many(Fields.Get(root,"entity"))){string id=Fields.Str(e,"id");object deleted=Fields.Get(e,"is_deleted");if(deleted!=null&&(Fields.S(deleted)=="True"||Fields.S(deleted)=="true"||Fields.S(deleted)=="1")){if(id!=null)f.Deleted.Add(id);continue;}
   object v=Fields.Get(e,"vehicle");if(v==null)continue;object trip=Fields.Get(v,"trip"),pos=Fields.Get(v,"position"),vehicle=Fields.Get(v,"vehicle");var r=new Dictionary<string,object>();
   r["entity_id"]=id;r["vehicle_id"]=Fields.Get(vehicle,"id");r["vehicle_label"]=Fields.Get(vehicle,"label");r["license_plate"]=Fields.Get(vehicle,"license_plate");
   foreach(string n in new string[]{"trip_id","route_id","direction_id","start_date","start_time"})r[n=="start_date"?"trip_start_date":n=="start_time"?"trip_start_time":n]=Fields.Get(trip,n);
   r["schedule_relationship"]=Fields.Enum(Fields.Get(trip,"schedule_relationship"),new string[]{"SCHEDULED","ADDED","UNSCHEDULED","CANCELED","UNKNOWN_4","REPLACEMENT","DUPLICATED","DELETED","NEW"});
   r["stop_id"]=Fields.Get(v,"stop_id");r["current_stop_sequence"]=Fields.Get(v,"current_stop_sequence");r["current_status"]=Fields.Enum(Fields.Get(v,"current_status"),Status);
   r["occupancy_status"]=Fields.Enum(Fields.Get(v,"occupancy_status"),Occupancy);r["occupancy_reported"]=Fields.Get(v,"occupancy_status")!=null;r["occupancy_percentage"]=Fields.Get(v,"occupancy_percentage");
   r["vehicle_timestamp"]=Fields.Get(v,"timestamp");r["vehicle_time_utc"]=Fields.Utc(r["vehicle_timestamp"]);
   foreach(string n in new string[]{"latitude","longitude","bearing","odometer","speed"})r[n=="speed"?"speed_mps":n]=Fields.Get(pos,n);
   r["congestion_level"]=Fields.Enum(Fields.Get(v,"congestion_level"),new string[]{"UNKNOWN_CONGESTION_LEVEL","RUNNING_SMOOTHLY","STOP_AND_GO","CONGESTION","SEVERE_CONGESTION"});
   r["multi_carriage_details"]=Fields.Get(v,"multi_carriage_details");
   foreach(string n in new string[]{"direction_id","current_stop_sequence","occupancy_percentage","vehicle_timestamp"})if(r[n]!=null)r[n]=Convert.ToInt64(r[n],CultureInfo.InvariantCulture);
   foreach(string n in new string[]{"latitude","longitude","bearing","speed_mps"})if(r[n]!=null)r[n]=Convert.ToSingle(r[n],CultureInfo.InvariantCulture);
   if(r["odometer"]!=null)r["odometer"]=Convert.ToDouble(r["odometer"],CultureInfo.InvariantCulture);
   if(r["multi_carriage_details"]!=null){var carriages=new List<object>();foreach(object car in Fields.Many(r["multi_carriage_details"])){var c=new Dictionary<string,object>();foreach(string n in new string[]{"id","label"})c[n]=Fields.Get(car,n);c["occupancy_status"]=Fields.Enum(Fields.Get(car,"occupancy_status"),Occupancy);foreach(string n in new string[]{"occupancy_percentage","carriage_sequence"}){object nval=Fields.Get(car,n);c[n]=nval==null?null:(object)Convert.ToInt64(nval,CultureInfo.InvariantCulture);}carriages.Add(c);}r["multi_carriage_details"]=carriages;}
   f.Rows.Add(r);
  }return f;
 }
}
// GTFS-Realtime wire reader. Unknown fields are skipped; their bytes remain in raw snapshots.
public static class Wire {
 class Def {public string Name,Kind;public bool Repeated;public Def(string n,string k,bool r){Name=n;Kind=k;Repeated=r;}}
 static Def D(string n,string k){return new Def(n,k,false);}static Def R(string n,string k){return new Def(n,k,true);}
 static readonly Dictionary<string,Dictionary<int,Def>> Schema=new Dictionary<string,Dictionary<int,Def>>{
 {"FeedMessage",new Dictionary<int,Def>{{1,D("header","FeedHeader")},{2,R("entity","FeedEntity")}}},
 {"FeedHeader",new Dictionary<int,Def>{{1,D("gtfs_realtime_version","s")},{2,D("incrementality","v")},{3,D("timestamp","v")}}},
 {"FeedEntity",new Dictionary<int,Def>{{1,D("id","s")},{2,D("is_deleted","v")},{4,D("vehicle","VehiclePosition")}}},
 {"VehiclePosition",new Dictionary<int,Def>{{1,D("trip","TripDescriptor")},{2,D("position","Position")},{3,D("current_stop_sequence","v")},{4,D("current_status","v")},{5,D("timestamp","v")},{6,D("congestion_level","v")},{7,D("stop_id","s")},{8,D("vehicle","VehicleDescriptor")},{9,D("occupancy_status","v")},{10,D("occupancy_percentage","v")},{11,R("multi_carriage_details","CarriageDetails")}}},
 {"TripDescriptor",new Dictionary<int,Def>{{1,D("trip_id","s")},{2,D("start_time","s")},{3,D("start_date","s")},{4,D("schedule_relationship","v")},{5,D("route_id","s")},{6,D("direction_id","v")}}},
 {"VehicleDescriptor",new Dictionary<int,Def>{{1,D("id","s")},{2,D("label","s")},{3,D("license_plate","s")}}},
 {"Position",new Dictionary<int,Def>{{1,D("latitude","f")},{2,D("longitude","f")},{3,D("bearing","f")},{4,D("odometer","d")},{5,D("speed","f")}}},
 {"CarriageDetails",new Dictionary<int,Def>{{1,D("id","s")},{2,D("label","s")},{3,D("occupancy_status","v")},{4,D("occupancy_percentage","i")},{5,D("carriage_sequence","v")}}}
 };
 static ulong Var(byte[] b,ref int p,int end){ulong n=0;for(int i=0;i<10;i++){if(p>=end)throw new FormatException("Truncated protobuf varint");byte x=b[p++];if(i==9&&x>1)throw new FormatException("Protobuf varint overflow");n|=(ulong)(x&127)<<(7*i);if((x&128)==0)return n;}throw new FormatException("Protobuf varint overflow");}
 public static Dictionary<string,object> Message(byte[] b,int p,int end,string type,int depth){if(depth>32)throw new FormatException("Protobuf nesting limit");var result=new Dictionary<string,object>();while(p<end){ulong tag=Var(b,ref p,end);int num=(int)(tag>>3),wire=(int)(tag&7);if(num<1)throw new FormatException("Invalid protobuf tag");Def def;Schema[type].TryGetValue(num,out def);object value=null;int count=0;
   if(wire==0){ulong n=Var(b,ref p,end);if(def!=null&&def.Kind!="v"&&def.Kind!="i")throw new FormatException("Unexpected wire type");value=def!=null&&def.Kind=="i"?(object)unchecked((int)n):n;}
   else if(wire==2){ulong n=Var(b,ref p,end);if(n>(ulong)(end-p))throw new FormatException("Truncated protobuf message");count=(int)n;if(def!=null){if(def.Kind=="s")value=new UTF8Encoding(false,true).GetString(b,p,count);else if(Schema.ContainsKey(def.Kind))value=Message(b,p,p+count,def.Kind,depth+1);else throw new FormatException("Unexpected wire type");}p+=count;}
   else if(wire==5||wire==1){count=wire==5?4:8;if(p+count>end)throw new FormatException("Truncated protobuf number");if(def!=null){if((wire==5&&def.Kind!="f")||(wire==1&&def.Kind!="d"))throw new FormatException("Unexpected wire type");byte[] tmp=new byte[count];Array.Copy(b,p,tmp,0,count);if(!BitConverter.IsLittleEndian)Array.Reverse(tmp);value=wire==5?(object)BitConverter.ToSingle(tmp,0):BitConverter.ToDouble(tmp,0);if(Double.IsNaN(Convert.ToDouble(value))||Double.IsInfinity(Convert.ToDouble(value)))throw new FormatException("Non-finite position value");}p+=count;}
   else throw new FormatException("Unsupported protobuf wire type");
   if(def!=null){if(def.Repeated){object a;if(!result.TryGetValue(def.Name,out a)){a=new List<object>();result[def.Name]=a;}((List<object>)a).Add(value);}else result[def.Name]=value;}
  }return result;}
}
public static class TextProto {
 static readonly Regex Token=new Regex(@"\G\s*(?:(?<comment>\#[^\r\n]*)|(?<str>""(?:\\.|[^""\\])*"")|(?<word>[A-Za-z_][A-Za-z_0-9.]*|[-+]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][-+]?\d+)?)|(?<punct>[:{}<>;,]))",RegexOptions.Compiled);
 public static object Parse(string s){int p=0;var tokens=new List<string>();while(p<s.Length){var m=Token.Match(s,p);if(!m.Success){if(String.IsNullOrWhiteSpace(s.Substring(p)))break;throw new FormatException("Invalid protobuf text near offset "+p);}p=m.Index+m.Length;if(!m.Groups["comment"].Success)tokens.Add(m.Groups["str"].Success?m.Groups["str"].Value:m.Groups["word"].Success?m.Groups["word"].Value:m.Groups["punct"].Value);}int i=0;return Block(tokens,ref i,null,0);}
 static object Block(List<string> t,ref int i,string end,int depth){if(depth>32)throw new FormatException("Text nesting limit");var d=new Dictionary<string,object>();while(i<t.Count){if(end!=null&&t[i]==end){i++;return d;}string key=t[i++];if(!Regex.IsMatch(key,@"^[A-Za-z_]\w*$"))throw new FormatException("Invalid protobuf field");if(i<t.Count&&t[i]==":")i++;if(i>=t.Count)throw new FormatException("Missing field value");string x=t[i++];object v;if(x=="{"||x=="<")v=Block(t,ref i,x=="{"?"}":">",depth+1);else if(x.StartsWith("\""))v=Json.Parse(x);else{long n;double f;if(long.TryParse(x,NumberStyles.Integer,CultureInfo.InvariantCulture,out n))v=n;else if(double.TryParse(x,NumberStyles.Float,CultureInfo.InvariantCulture,out f))v=f;else v=x;}
  object old;if(d.TryGetValue(key,out old)){var list=old as List<object>;if(list==null){list=new List<object>();list.Add(old);d[key]=list;}list.Add(v);}else d[key]=v;if(i<t.Count&&(t[i]==","||t[i]==";"))i++;}if(end!=null)throw new FormatException("Unclosed protobuf text message");return d;}
}
// Windows includes this SQLite library; no database service or NuGet install is needed.
public sealed class Db : IDisposable {
 const string Lib="winsqlite3.dll";IntPtr H;
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_close_v2(IntPtr db);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_busy_timeout(IntPtr db,int ms);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern IntPtr sqlite3_errmsg(IntPtr db);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_prepare_v2(IntPtr db,byte[] sql,int n,out IntPtr stmt,IntPtr tail);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]internal static extern int sqlite3_step(IntPtr stmt);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]internal static extern int sqlite3_finalize(IntPtr stmt);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_bind_text(IntPtr stmt,int index,byte[] text,int n,IntPtr destructor);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_bind_null(IntPtr stmt,int index);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_reset(IntPtr stmt);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_clear_bindings(IntPtr stmt);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]internal static extern IntPtr sqlite3_column_text(IntPtr stmt,int col);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_changes(IntPtr db);
 internal static string Utf8(IntPtr p){if(p==IntPtr.Zero)return null;int n=0;while(Marshal.ReadByte(p,n)!=0)n++;byte[] b=new byte[n];Marshal.Copy(p,b,0,n);return Encoding.UTF8.GetString(b);}
 public Db(string file){int rc=sqlite3_open_v2(Encoding.UTF8.GetBytes(file+"\0"),out H,2|4|0x10000,IntPtr.Zero);if(rc!=0){Dispose();throw new IOException("Could not open the local SQLite database (code "+rc+")");}sqlite3_busy_timeout(H,5000);}
 public void Dispose(){if(H!=IntPtr.Zero){sqlite3_close_v2(H);H=IntPtr.Zero;}}
 internal void Check(int rc){if(rc!=0&&rc!=100&&rc!=101)throw new IOException("SQLite: "+Utf8(sqlite3_errmsg(H)));}
 public Stmt Prepare(string sql){IntPtr p;byte[] b=Encoding.UTF8.GetBytes(sql+"\0");Check(sqlite3_prepare_v2(H,b,b.Length,out p,IntPtr.Zero));return new Stmt(this,p);}
 public void Exec(string sql){using(var s=Prepare(sql)){s.Next();}}
 public sealed class Stmt:IDisposable{Db D;IntPtr P;internal Stmt(Db d,IntPtr p){D=d;P=p;}public void Bind(params object[] args){D.Check(sqlite3_reset(P));D.Check(sqlite3_clear_bindings(P));for(int i=0;i<args.Length;i++){if(args[i]==null)D.Check(sqlite3_bind_null(P,i+1));else{byte[] b=Encoding.UTF8.GetBytes(Fields.S(args[i]));D.Check(sqlite3_bind_text(P,i+1,b,b.Length,new IntPtr(-1)));}}}public bool Next(){int n=sqlite3_step(P);D.Check(n);return n==100;}public string Text(int col){return Utf8(sqlite3_column_text(P,col));}public void Dispose(){if(P!=IntPtr.Zero){sqlite3_finalize(P);P=IntPtr.Zero;}}}
 public static void Init(string file){using(var d=new Db(file)){d.Exec("PRAGMA journal_mode=WAL");d.Exec("PRAGMA synchronous=FULL");d.Exec("CREATE TABLE IF NOT EXISTS observations (fingerprint TEXT PRIMARY KEY, collected_utc TEXT NOT NULL, vehicle_id TEXT, route_id TEXT, trip_id TEXT, stop_id TEXT, occupancy_status TEXT, payload TEXT NOT NULL)");d.Exec("CREATE INDEX IF NOT EXISTS obs_date ON observations(collected_utc)");d.Exec("CREATE INDEX IF NOT EXISTS obs_vehicle_date ON observations(vehicle_id,collected_utc)");d.Exec("CREATE INDEX IF NOT EXISTS obs_route_date ON observations(route_id,collected_utc)");d.Exec("CREATE TABLE IF NOT EXISTS polls (id INTEGER PRIMARY KEY, collected_utc TEXT NOT NULL, feed_time_utc TEXT, vehicles INTEGER NOT NULL, inserted INTEGER NOT NULL, format TEXT, raw_path TEXT)");}}
 public int Save(Feed f,string now,string raw){int count=0;using(var d=Prepare("INSERT OR IGNORE INTO observations VALUES(?,?,?,?,?,?,?,?)")){Exec("BEGIN IMMEDIATE");try{foreach(var r in f.Rows){r["collected_utc"]=now;r["feed_timestamp"]=Fields.Get(f.Header,"timestamp");r["feed_time_utc"]=Fields.Utc(r["feed_timestamp"]);string hash=Fingerprint(r);r["fingerprint"]=hash;d.Bind(hash,now,r["vehicle_id"],r["route_id"],r["trip_id"],r["stop_id"],r["occupancy_status"],Json.Write(r));d.Next();count+=sqlite3_changes(H);}
   using(var p=Prepare("INSERT INTO polls(collected_utc,feed_time_utc,vehicles,inserted,format,raw_path) VALUES(?,?,?,?,?,?)")){p.Bind(now,Fields.Utc(Fields.Get(f.Header,"timestamp")),f.Rows.Count,count,f.Format,raw);p.Next();}Exec("COMMIT");}catch{Exec("ROLLBACK");throw;}}return count;}
 public static string Fingerprint(Dictionary<string,object> r){var b=new StringBuilder();var keys=new List<string>(r.Keys);keys.Sort(StringComparer.Ordinal);foreach(string key in keys){if(key=="entity_id"||key=="collected_utc"||key=="feed_timestamp"||key=="feed_time_utc"||key=="fingerprint")continue;b.Append(key).Append(':').Append(Json.Write(r[key])).Append('\n');}if(r["vehicle_timestamp"]==null)b.Append("fallback_feed_timestamp:").Append(Json.Write(r["feed_timestamp"]));using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(Encoding.UTF8.GetBytes(b.ToString()))).Replace("-","").ToLowerInvariant();}
 public long Count(){using(var s=Prepare("SELECT COUNT(*) FROM observations")){s.Next();return Int64.Parse(s.Text(0),CultureInfo.InvariantCulture);}}
 public List<object> Days(){var a=new List<object>();using(var s=Prepare("SELECT substr(collected_utc,1,10), COUNT(*) FROM observations GROUP BY substr(collected_utc,1,10) ORDER BY 1 DESC")){while(s.Next())a.Add(new Dictionary<string,object>{{"date",s.Text(0)},{"count",Int64.Parse(s.Text(1))}});}return a;}
 static string Where(Dictionary<string,string> q,List<object> args){string day=Q(q,"date");DateTime d;if(!DateTime.TryParseExact(day,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out d))throw new ArgumentException("Select a collection date (UTC)");args.Add(d.ToString("yyyy-MM-dd")+"T00:00:00.000Z");args.Add(d.AddDays(1).ToString("yyyy-MM-dd")+"T00:00:00.000Z");string w=" WHERE collected_utc>=? AND collected_utc<?";foreach(string key in new string[]{"vehicle_id","route_id","trip_id","stop_id","occupancy_status"}){string v=Q(q,key);if(!String.IsNullOrEmpty(v)){if(key=="occupancy_status"&&v=="__missing"){w+=" AND occupancy_status IS NULL";}else{w+=" AND "+key+"=?";args.Add(v);}}}return w;}
 public static string Q(Dictionary<string,string> q,string k){string v;return q.TryGetValue(k,out v)?v:null;}
 public object History(Dictionary<string,string> q){var args=new List<object>();string w=Where(q,args);int page;Int32.TryParse(Q(q,"page"),out page);page=Math.Max(0,Math.Min(page,1000000));long count;using(var s=Prepare("SELECT COUNT(*) FROM observations"+w)){s.Bind(args.ToArray());s.Next();count=Int64.Parse(s.Text(0));}var a=new List<object>();using(var s=Prepare("SELECT payload FROM observations"+w+" ORDER BY collected_utc DESC, rowid DESC LIMIT 200 OFFSET "+(page*200).ToString(CultureInfo.InvariantCulture))){s.Bind(args.ToArray());while(s.Next())a.Add(Json.Parse(s.Text(0)));}return new Dictionary<string,object>{{"rows",a},{"total",count},{"page",page},{"page_size",200}};}
 public static readonly string[] CsvColumns={"collected_utc","vehicle_time_utc","feed_time_utc","vehicle_id","vehicle_label","license_plate","route_id","trip_id","direction_id","trip_start_date","trip_start_time","schedule_relationship","stop_id","current_stop_sequence","current_status","occupancy_status","occupancy_reported","occupancy_percentage","latitude","longitude","bearing","speed_mps","odometer","congestion_level","vehicle_timestamp","feed_timestamp","entity_id","multi_carriage_details","fingerprint"};
 static string Csv(object v){string s=v is IDictionary||v is IList?Json.Write(v):Fields.S(v)??""; // Protect spreadsheet imports from formula injection in IDs/labels.
  if(s.Length>0&&("=+@\t\r".IndexOf(s[0])>=0||(s[0]=='-'&&!Regex.IsMatch(s,@"^-\d+(\.\d+)?$"))))s="'"+s;return "\""+s.Replace("\"","\"\"")+"\"";}
 public void Export(Dictionary<string,string> q,TextWriter writer){var args=new List<object>();string w=Where(q,args);writer.WriteLine(String.Join(",",CsvColumns));using(var s=Prepare("SELECT payload FROM observations"+w+" ORDER BY collected_utc, rowid")){s.Bind(args.ToArray());while(s.Next()){var r=(Dictionary<string,object>)Json.Parse(s.Text(0));var a=new List<string>();foreach(string key in CsvColumns)a.Add(Csv(Fields.Get(r,key)));writer.WriteLine(String.Join(",",a.ToArray()));}}}
}
public sealed class Collector : IDisposable {
 readonly object Gate=new object();readonly string Url,Folder,Database,Assets,Token;readonly int Interval,Timeout;readonly bool Credentials,Raw;volatile bool Running;Thread PollThread,ServerThread;TcpListener Listener;HttpClient ActiveClient;Semaphore Slots=new Semaphore(12,12);
 Dictionary<string,Dictionary<string,object>> Latest=new Dictionary<string,Dictionary<string,object>>();Dictionary<string,object> State=new Dictionary<string,object>();long Total;public string DashboardUrl{get;private set;}
 public Collector(string url,string folder,string assets,int interval,int timeout,bool credentials,bool raw){Uri uri;if(!Uri.TryCreate(url,UriKind.Absolute,out uri)||(uri.Scheme!="http"&&uri.Scheme!="https")||!String.IsNullOrEmpty(uri.UserInfo))throw new ArgumentException("Use an http(s) feed URL without username/password user-info");Url=url;Folder=folder;Assets=assets;Interval=interval;Timeout=timeout;Credentials=credentials;Raw=raw;Database=Path.Combine(folder,"apc-history.sqlite");Token=Guid.NewGuid().ToString("N");}
 public void Start(){Directory.CreateDirectory(Folder);Db.Init(Database);using(var d=new Db(Database))Total=d.Count();State["total_saved"]=Total;State["interval_seconds"]=Interval;State["last_error"]=null;State["started_utc"]=Now();State["database_path"]=Database;Listener=new TcpListener(IPAddress.Loopback,0);Listener.Start(16);int port=((IPEndPoint)Listener.LocalEndpoint).Port;DashboardUrl="http://127.0.0.1:"+port+"/"+Token+"/";Running=true;PollThread=new Thread(PollLoop);PollThread.IsBackground=true;PollThread.Start();ServerThread=new Thread(Serve);ServerThread.IsBackground=true;ServerThread.Start();}
 public static string Now(){return DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");}
 public string StatusJson(){lock(Gate){return Json.Write(new Dictionary<string,object>(State));}}
 void Log(string text){try{File.AppendAllText(Path.Combine(Folder,"collector.log"),Now()+" "+text+Environment.NewLine);}catch{}}
 void PollLoop(){while(Running){lock(Gate){State["fetching"]=true;State["last_attempt_utc"]=Now();}try{byte[] b=Download();Feed f=Feed.Decode(b);string now=Now();string raw=null;if(Raw){string dir=Path.Combine("raw",DateTime.UtcNow.ToString("yyyy-MM-dd"));Directory.CreateDirectory(Path.Combine(Folder,dir));raw=Path.Combine(dir,DateTime.UtcNow.ToString("HHmmssfff")+"-"+Guid.NewGuid().ToString("N")+".feed.gz");using(var fs=new FileStream(Path.Combine(Folder,raw),FileMode.CreateNew,FileAccess.Write))using(var gz=new GZipStream(fs,CompressionMode.Compress)){gz.Write(b,0,b.Length);}}
   int saved;using(var db=new Db(Database))saved=db.Save(f,now,raw);lock(Gate){if(!f.Differential)Latest.Clear();foreach(string id in f.Deleted)Latest.Remove(id);foreach(var r in f.Rows){string key=Fields.S(r["entity_id"])??Fields.S(r["vehicle_id"])??Fields.S(r["fingerprint"]);Latest[key]=r;}Total+=saved;State["total_saved"]=Total;State["last_saved"]=saved;State["last_success_utc"]=now;State["feed_time_utc"]=Fields.Utc(Fields.Get(f.Header,"timestamp"));State["feed_format"]=f.Format;State["incrementality"]=f.Differential?"DIFFERENTIAL":"FULL_DATASET";State["last_error"]=null;State["consecutive_errors"]=0;State["vehicles_in_response"]=f.Rows.Count;}}
   catch(Exception ex){string msg=ex is WebException?"Feed network request failed ("+((WebException)ex).Status+")":ex is InvalidOperationException||ex is FormatException||ex is IOException?ex.Message:"Collector failed: "+ex.GetType().Name; // Never log the configured URL/token.
    lock(Gate){State["last_error"]=msg;State["last_error_utc"]=Now();object n;State.TryGetValue("consecutive_errors",out n);State["consecutive_errors"]=Convert.ToInt32(n)+1;}Log(msg);}
   finally{lock(Gate){State["fetching"]=false;State["next_poll_utc"]=DateTime.UtcNow.AddSeconds(Interval).ToString("yyyy-MM-ddTHH:mm:ss.fffZ");}}
   for(int i=0;i<Interval*10&&Running;i++)Thread.Sleep(100);
  }}
 byte[] Download(){using(var handler=new HttpClientHandler()){handler.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;handler.UseDefaultCredentials=Credentials;handler.AllowAutoRedirect=false;using(var client=new HttpClient(handler)){ActiveClient=client;client.Timeout=TimeSpan.FromSeconds(Timeout);client.MaxResponseContentBufferSize=64*1024*1024;client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent","CityAPCCollector/1.0");client.DefaultRequestHeaders.TryAddWithoutValidation("Accept","application/x-protobuf, application/octet-stream, application/json, text/plain");try{using(var response=client.GetAsync(Url).GetAwaiter().GetResult()){if((int)response.StatusCode!=200)throw new InvalidOperationException("Feed returned HTTP "+(int)response.StatusCode+". Check the URL, token, and city-network access. Redirects are disabled; use the final feed URL.");return response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();}}catch(HttpRequestException){throw new InvalidOperationException("Feed network request failed. Check city-network access, proxy, TLS certificate trust, and the URL. The download limit is 64 MB.");}catch(System.Threading.Tasks.TaskCanceledException){throw new InvalidOperationException("Feed request timed out or was stopped.");}finally{ActiveClient=null;}}}}

 object Live(){lock(Gate){var rows=new List<object>();int withOccupancy=0;foreach(var r in Latest.Values){rows.Add(r);if((bool)r["occupancy_reported"])withOccupancy++;}var state=new Dictionary<string,object>(State);state["live_vehicles"]=rows.Count;state["occupancy_reported"]=withOccupancy;return new Dictionary<string,object>{{"state",state},{"rows",rows}};}}
 void Serve(){while(Running){TcpClient c;try{c=Listener.AcceptTcpClient();}catch{break;}if(!Slots.WaitOne(0)){c.Close();continue;}ThreadPool.QueueUserWorkItem(delegate{try{Handle(c);}catch{}finally{c.Close();Slots.Release();}});}}
 void Handle(TcpClient client){client.ReceiveTimeout=5000;client.SendTimeout=30000;using(var stream=client.GetStream()){var header=new List<byte>();while(header.Count<16384){int b=stream.ReadByte();if(b<0)return;header.Add((byte)b);int n=header.Count;if(n>=4&&header[n-4]==13&&header[n-3]==10&&header[n-2]==13&&header[n-1]==10)break;}if(header.Count>=16384){Reply(stream,431,"text/plain",Encoding.UTF8.GetBytes("Request too large"),null);return;}string[] lines=Encoding.ASCII.GetString(header.ToArray()).Split(new string[]{"\r\n"},StringSplitOptions.None);string[] first=lines[0].Split(' ');string host=null;foreach(string line in lines){if(line.StartsWith("Host:",StringComparison.OrdinalIgnoreCase))host=line.Substring(5).Trim();}string expected="127.0.0.1:"+((IPEndPoint)Listener.LocalEndpoint).Port;if(first.Length!=3||first[0]!="GET"||host!=expected){Reply(stream,403,"text/plain",Encoding.UTF8.GetBytes("Forbidden"),null);return;}
  string target=first[1];string prefix="/"+Token+"/";if(!target.StartsWith(prefix,StringComparison.Ordinal)){Reply(stream,404,"text/plain",Encoding.UTF8.GetBytes("Not found"),null);return;}string rest=target.Substring(prefix.Length);int qi=rest.IndexOf('?');string path=qi<0?rest:rest.Substring(0,qi);var query=new Dictionary<string,string>();if(qi>=0)foreach(string part in rest.Substring(qi+1).Split('&')){int eq=part.IndexOf('=');if(eq>0)query[Uri.UnescapeDataString(part.Substring(0,eq))]=Uri.UnescapeDataString(part.Substring(eq+1).Replace('+',' '));}
  try{if(path=="api/live"){ReplyJson(stream,Live());}else if(path=="api/days"){using(var db=new Db(Database))ReplyJson(stream,db.Days());}else if(path=="api/history"){using(var db=new Db(Database))ReplyJson(stream,db.History(query));}else if(path=="export.csv"){ // Validate filters before writing the HTTP success header.
    using(var db=new Db(Database)){var validate=new Dictionary<string,string>(query);db.History(validate);WriteHeader(stream,200,"text/csv; charset=utf-8",null,"attachment; filename=apc-"+Db.Q(query,"date")+".csv");using(var writer=new StreamWriter(stream,new UTF8Encoding(true),65536,true)){writer.NewLine="\r\n";db.Export(query,writer);writer.Flush();}}}
   else if(path==""||path=="app.js"||path=="style.css"){string file=path==""?"dashboard.html":path;Reply(stream,200,path==""?"text/html; charset=utf-8":path=="app.js"?"text/javascript; charset=utf-8":"text/css; charset=utf-8",File.ReadAllBytes(Path.Combine(Assets,file)),null);}
   else Reply(stream,404,"text/plain",Encoding.UTF8.GetBytes("Not found"),null);
  }catch(ArgumentException ex){Reply(stream,400,"text/plain",Encoding.UTF8.GetBytes(ex.Message),null);}catch(IOException){throw;}catch{Reply(stream,500,"text/plain",Encoding.UTF8.GetBytes("Local data request failed. Check collector.log and disk space."),null);}
 }}
 static void ReplyJson(Stream s,object o){Reply(s,200,"application/json; charset=utf-8",Encoding.UTF8.GetBytes(Json.Write(o)),null);}
 static void Reply(Stream s,int code,string type,byte[] body,string disposition){WriteHeader(s,code,type,body.Length,disposition);s.Write(body,0,body.Length);}
 static void WriteHeader(Stream s,int code,string type,int? length,string disposition){string h="HTTP/1.1 "+code+" "+(code==200?"OK":"Error")+"\r\nContent-Type: "+type+"\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'self'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src 'self'; frame-ancestors 'none'; base-uri 'none'\r\n";if(length!=null)h+="Content-Length: "+length+"\r\n";if(disposition!=null)h+="Content-Disposition: "+disposition+"\r\n";byte[] b=Encoding.ASCII.GetBytes(h+"\r\n");s.Write(b,0,b.Length);}
 public void Dispose(){Running=false;try{if(ActiveClient!=null)ActiveClient.CancelPendingRequests();}catch{}if(Listener!=null)Listener.Stop();if(PollThread!=null)PollThread.Join(6000);if(ServerThread!=null)ServerThread.Join(1000);}
}
}
