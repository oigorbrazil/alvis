using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Alvis.Native;
// Numbers, money, dates and units as a Brazilian says them. The voice that runs on this computer stumbles on digits.
internal static class SpokenNumbers
{
 static readonly string[] small=["zero","um","dois","três","quatro","cinco","seis","sete","oito","nove","dez","onze","doze","treze","quatorze","quinze","dezesseis","dezessete","dezoito","dezenove"],
  tens=["","","vinte","trinta","quarenta","cinquenta","sessenta","setenta","oitenta","noventa"],hundreds=["","cento","duzentos","trezentos","quatrocentos","quinhentos","seiscentos","setecentos","oitocentos","novecentos"],
  months=["janeiro","fevereiro","março","abril","maio","junho","julho","agosto","setembro","outubro","novembro","dezembro"],
  first=["","primeir","segund","terceir","quart","quint","sext","sétim","oitav","non"],firstTens=["","décim","vigésim","trigésim","quadragésim","quinquagésim","sexagésim","septuagésim","octogésim","nonagésim"];
 static readonly (string One,string Many)[] scales=[("",""),("mil","mil"),("milhão","milhões"),("bilhão","bilhões"),("trilhão","trilhões")];
 static string Group(int n,bool she)
 {
  if(n==100)return "cem";var said=new List<string>();
  if(n>=100){var h=hundreds[n/100];said.Add(she&&n>=200?h[..^2]+"as":h);n%=100;}
  if(n>=20){said.Add(tens[n/10]);n%=10;if(n==0)return string.Join(" e ",said);}
  if(n>0||said.Count==0)said.Add(she&&n is 1 or 2&&she?n==1?"uma":"duas":small[n]);
  return string.Join(" e ",said);
 }
 internal static string Say(long n,bool she=false)
 {
  if(n==0)return "zero";if(n<0)return "menos "+Say(-n,she);if(n>=1_000_000_000_000_000)return Digits(n.ToString(CultureInfo.InvariantCulture));
  var groups=new List<int>();for(;n>0;n/=1000)groups.Add((int)(n%1000));var said=new StringBuilder();int last=groups.FindIndex(g=>g>0);
  for(int i=groups.Count-1;i>=0;i--){
   int g=groups[i];if(g==0)continue;
   if(said.Length>0)said.Append(i==last&&(g<100||g%100==0)?" e ":" ");
   said.Append(i==1&&g==1?"mil":Group(g,she&&i<2)+(i==0?"":" "+(g==1?scales[i].One:scales[i].Many)));
  }
  return said.ToString();
 }
 static string Digits(string digits)=>string.Join(" ",digits.Where(char.IsAsciiDigit).Select(d=>small[d-'0']));
 static string Ordinal(int n,bool she)
 {
  if(n is 0 or >99)return Say(n,she);char end=she?'a':'o';
  return string.Join(" ",new[]{n>=10?firstTens[n/10]+end:"",n%10>0?first[n%10]+end:""}.Where(s=>s!=""));
 }

 const string Number=@"\d{1,3}(?:\.\d{3})+(?:,\d+)?|\d+(?:,\d+)?";
 static (string Whole,string Part) Split(string number){var both=number.Replace(".","").Split(',');return(both[0],both.Length>1?both[1]:"");}
 static string Whole(string digits,bool she)=>digits.Length>15||digits.Length>1&&digits[0]=='0'?Digits(digits):Say(long.Parse(digits,CultureInfo.InvariantCulture),she);
 static string Fraction(string digits){var rest=digits.TrimStart('0');return string.Join(" ",new[]{Digits(digits[..^rest.Length]),rest==""?"":rest.Length>3?Digits(rest):Say(long.Parse(rest,CultureInfo.InvariantCulture))}.Where(s=>s!=""));}
 static string Read(string number,bool she=false){var (whole,part)=Split(number);return Whole(whole,she)+(part.Trim('0')==""?"":" vírgula "+Fraction(part));}
 static bool Single(string number)=>Split(number) is var (whole,part)&&part.Trim('0')==""&&whole=="1";
 static readonly Dictionary<string,(string One,string Many)> coins=new(){["R$"]=("real","reais"),["US$"]=("dólar","dólares"),["U$"]=("dólar","dólares"),["$"]=("dólar","dólares"),["€"]=("euro","euros"),["£"]=("libra","libras")};
 static string Money(string coin,string number,string scale)
 {
  var (one,many)=coins[coin];bool she=coin=="£";var (whole,part)=Split(number);
  if(scale!="")return(scale=="mil"&&number=="1"?"mil":Read(number,she)+" "+scale)+(scale=="mil"?" ":" de ")+many;
  if(part.Length>2)return Read(number,she)+" "+many;
  long amount=whole.Length>15?-1:long.Parse(whole,CultureInfo.InvariantCulture),cents=part==""?0:int.Parse(part.PadRight(2,'0'),CultureInfo.InvariantCulture);
  var said=cents>0&&amount==0?"":Whole(whole.TrimStart('0') is {Length:>0} clean?clean:"0",she)+(amount>0&&amount%1_000_000==0?" de ":" ")+(amount==1?one:many);
  return said+(cents==0?"":(said==""?"":" e ")+Say(cents)+(cents==1?" centavo":" centavos"));
 }
 // The longer names come first, so that "km/h" is not read as "km".
 static readonly (string Mark,string One,string Many)[] units=[("km/h","quilômetro por hora","quilômetros por hora"),("km²","quilômetro quadrado","quilômetros quadrados"),("m²","metro quadrado","metros quadrados"),("m³","metro cúbico","metros cúbicos"),
  ("kWh","quilowatt-hora","quilowatts-hora"),("GHz","giga-hertz","giga-hertz"),("MHz","mega-hertz","mega-hertz"),("kHz","quilo-hertz","quilo-hertz"),("Hz","hertz","hertz"),("min","minuto","minutos"),("fps","quadro por segundo","quadros por segundo"),
  ("°C","grau Celsius","graus Celsius"),("ºC","grau Celsius","graus Celsius"),("°F","grau Fahrenheit","graus Fahrenheit"),("ºF","grau Fahrenheit","graus Fahrenheit"),("km","quilômetro","quilômetros"),("cm","centímetro","centímetros"),("mm","milímetro","milímetros"),("kg","quilo","quilos"),("mg","miligrama","miligramas"),
  ("ml","mililitro","mililitros"),("mL","mililitro","mililitros"),("ms","milissegundo","milissegundos"),("px","pixel","pixels"),("kW","quilowatt","quilowatts"),("TB","terabyte","terabytes"),("GB","gigabyte","gigabytes"),("MB","megabyte","megabytes"),("KB","quilobyte","quilobytes"),("kB","quilobyte","quilobytes"),
  ("°","grau","graus"),("%","por cento","por cento"),("h","hora","horas"),("m","metro","metros"),("g","grama","gramas"),("s","segundo","segundos"),("L","litro","litros"),("W","watt","watts"),("V","volt","volts")];
 static readonly Regex masculine=new(@"^(?:dias?|mapas?|clima|planetas?|cometas?|\w+(?:[eo]ma|grama|trauma)s?)$"),
  feminine=new(@"(?:as?|ção|ções|são|sões|dades?|gem|gens|tudes?)$|^(?:vez|vezes|noites?|partes?|classes?|fases?|bases?|chaves?|mulher(?:es)?|cor(?:es)?|flor(?:es)?|mães?|mãos?|redes?|fontes?|séries?|frases?|análises?|telefonista|lentes?)$");
 static readonly HashSet<string> neither=["para","cada","agora","ainda","pela","pelas","contra","fora","seja","fica","essa","essas","esta","estas","está","será","nela","nelas","dela","delas","nessa","nesta","mesma","toda","todas","trata","mostra","falta","passa","volta","entra","chega"];
 static bool She(string word){word=word.ToLowerInvariant();return word.Length>=3&&!neither.Contains(word)&&!masculine.IsMatch(word)&&feminine.IsMatch(word)&&(word.Length>3||!word.EndsWith('a')&&!word.EndsWith("as"));}
 static string Clock(string hour,string minute)=>Say(int.Parse(hour),true)+(minute is "" or "00"?int.Parse(hour)==1?" hora":" horas":" e "+Say(int.Parse(minute)));
 static string Date(string day,string month,string year){int d=int.Parse(day);return(d==1?"primeiro":Say(d))+" de "+months[int.Parse(month)-1]+(year==""?"":" de "+Say(int.Parse(year)+(year.Length==2?2000:0)));}

 static readonly (Regex Find,MatchEvaluator Say)[] steps=[
  (new(@"\bn[º°]\s*(?=\d)",RegexOptions.IgnoreCase),_=>"número "),
  (new($@"(-\s?)?(R\$|US\$|U\$|\$|€|£)\s?(-)?({Number})(?![\d.]*\d)(?:\s(mil|milhão|milhões|bilhão|bilhões|trilhão|trilhões)\b)?"),m=>(m.Groups[1].Success||m.Groups[3].Success?"menos ":"")+Money(m.Groups[2].Value,m.Groups[4].Value,m.Groups[5].Value)),
  (new(@"(?<=\w)/(?=(?:m[êe]s|dia|ano|hora|semana|pessoa|usuário|unidade)\b)"),_=>" por "),
  (new(@"(?<![\d/.-])(0?[1-9]|[12]\d|3[01])/(0?[1-9]|1[0-2])/(\d{4}|\d{2})(?![\d/])"),m=>Date(m.Groups[1].Value,m.Groups[2].Value,m.Groups[3].Value)),
  (new(@"(?<![\d/.-])(\d{4})-(0[1-9]|1[0-2])-(0[1-9]|[12]\d|3[01])(?![\d-])"),m=>Date(m.Groups[3].Value,m.Groups[2].Value,m.Groups[1].Value)),
  (new(@"(?<=\b(?:dia|em|até|desde|de|para|no|entre|e|a)\s)(0[1-9]|[12]\d|3[01])/(0[1-9]|1[0-2])(?![\d/])",RegexOptions.IgnoreCase),m=>Date(m.Groups[1].Value,m.Groups[2].Value,"")),
  (new(@"(?<![\d:.,])([01]?\d|2[0-3]):([0-5]\d)(?::[0-5]\d)?(?![\d:])"),m=>Clock(m.Groups[1].Value,m.Groups[2].Value)),
  (new(@"(?<=\b(?:às|as|das|até|pelas)\s)([01]?\d|2[0-3])h([0-5]\d)(?:min)?\b",RegexOptions.IgnoreCase),m=>Clock(m.Groups[1].Value,m.Groups[2].Value)),
  (new(@"(?<![\d.,])(\d{1,3})\s?h\s?([0-5]?\d)(?:\s?min)?\b"),m=>Clock(m.Groups[1].Value,"")+(int.Parse(m.Groups[2].Value) is >0 and var minutes?" e "+Say(minutes)+(minutes==1?" minuto":" minutos"):"")),
  (new(@"(?<![\d.])\d+(?:\.\d+){2,}(?!\d|,\d)"),m=>Regex.IsMatch(m.Value,@"^\d{1,3}(?:\.\d{3})+$")?m.Value:string.Join(" ponto ",m.Value.Split('.').Select(n=>Whole(n,false)))),
  (new(@"(?<=\d)\s?[–-]\s?(?=\d)"),_=>" a "),(new(@"(?<=\d)/(?=\d)"),_=>" de "),
  (new(@"(?<![\w)-])[-−](?=\d)"),_=>"menos "),(new(@"\+\s?(?=\d)"),_=>" mais "),(new(@"(?:\bcerca de\s+)?~\s?(?=\d)",RegexOptions.IgnoreCase),_=>"cerca de "),
  (new(@"(?<![\w.,])(\d+)x\b"),m=>Whole(m.Groups[1].Value,true)+(m.Groups[1].Value=="1"?" vez":" vezes")),
  (new($@"(?<![\w.,])({Number}|\d+\.\d+)\s?({string.Join("|",units.Select(u=>Regex.Escape(u.Mark)))})(?![\w/²³])"),m=>{
   var unit=units.First(u=>u.Mark==m.Groups[2].Value);var number=m.Groups[1].Value;if(Regex.IsMatch(number,@"\.(?!\d{3}(?:\D|$))"))number=number.Replace('.',',');
   return Read(number,unit.Mark=="h")+" "+(Single(number)?unit.One:unit.Many);}),
  (new(@"(?<![\w.,])(\d{1,3})([ºª])"),m=>Ordinal(int.Parse(m.Groups[1].Value),m.Groups[2].Value=="ª")),
  (new(@"(?<![\d.])(\d+)\.(\d+)(?!\d|\.\d)"),m=>m.Groups[2].Length==3&&m.Groups[1].Length<4&&m.Groups[1].Value!="0"?m.Value:Whole(m.Groups[1].Value,false)+" ponto "+Fraction0(m.Groups[2].Value)),
  (new($@"(?<before>(?<=\p{{L}})-?)?(?<n>{Number})(?=(?:\s+mil)?\s+(?<word>\p{{L}}+))?(?<after>(?=\p{{L}}))?"),m=>(m.Groups["before"].Success?" ":"")+Read(m.Groups["n"].Value,m.Groups["word"].Success&&She(m.Groups["word"].Value))+(m.Groups["after"].Success?" ":""))];
 static string Fraction0(string digits)=>digits.Trim('0')==""?Digits(digits):Fraction(digits);
 internal static string Spell(string text)
 {
  if(!text.Any(char.IsAsciiDigit))return text;foreach(var (find,say) in steps)text=find.Replace(text,say);
  return Regex.Replace(text,@"(?<=\S) {2,}"," ");
 }
}
