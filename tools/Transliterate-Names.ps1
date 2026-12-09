<#
    青的角色名称汉化补全 —— 名字音译引擎
    ------------------------------------------------------------
    用途：把 _work\keys 下的英文名字清单（核心池 + names.xml 的 26042 条）
          批量转成中文音译，输出到 _work\translated。

    工作方式：
      1. 先查「已精翻词典」：_work\translated\*.csv（人工逐条翻过的核心名/散件名）
         以及本脚本内的 HIGH_FREQ 高频表（常见人名词干，保证一致性与质量）。
      2. 查不到再走音节音译：按「最长匹配」把英文切成音节，再按辅音+元音表拼中文。
      3. 词组（空格分隔）逐词处理。

    这个引擎定位是「兜底」：names.xml 里 2.6 万个随机名字无法逐条人工翻，
    引擎产物保证「读得通、风格统一」，核心与派系名仍由人工精翻覆盖。

    用法：
      powershell -NoProfile -File .\tools\Transliterate-Names.ps1
      powershell -NoProfile -File .\tools\Transliterate-Names.ps1 -Preview 40
#>
param(
    [string]$KeysDir = (Join-Path $PSScriptRoot '..\_work\keys'),
    [string]$OutputDir = (Join-Path $PSScriptRoot '..\_work\auto'),
    [string]$DictDir = (Join-Path $PSScriptRoot '..\_work\translated'),
    [string[]]$Files = @('solid_First.txt', 'solid_Last.txt', 'solid_Nick.txt'),
    [int]$Preview = 0
)

$ErrorActionPreference = 'Stop'

# =====================================================================
# 1. 高频词典：人工校准过的常见名/常见词，优先级最高
# =====================================================================
$HIGH_FREQ = @{}
$highFreqPairs = @'
john=约翰
james=詹姆斯
robert=罗伯特
michael=迈克尔
william=威廉
david=大卫
richard=理查德
joseph=约瑟夫
thomas=托马斯
charles=查尔斯
mary=玛丽
patricia=帕特里夏
jennifer=珍妮弗
linda=琳达
elizabeth=伊丽莎白
barbara=芭芭拉
susan=苏珊
jessica=杰西卡
sarah=萨拉
karen=卡伦
smith=史密斯
johnson=约翰逊
williams=威廉姆斯
brown=布朗
jones=琼斯
garcia=加西亚
miller=米勒
davis=戴维斯
rodriguez=罗德里格斯
martinez=马丁内斯
black=布莱克
white=怀特
green=格林
young=扬
king=金
lee=李
hall=霍尔
wood=伍德
hill=希尔
green=格林
grey=格雷
gray=格雷
stone=斯通
rivers=里弗斯
springs=斯普林斯
spring=斯普林
lake=莱克
lakes=莱克斯
river=里弗
field=菲尔德
fields=菲尔兹
ford=福特
bridge=布里奇
burg=伯格
borough=伯勒
ton=顿
town=敦
ville=维尔
dale=代尔
vale=韦尔
mont=蒙特
mount=芒特
crest=克雷斯特
land=兰
wood=伍德
view=维尤
park=帕克
heights=海茨
beach=比奇
creek=克里克
falls=福尔斯
valley=瓦利
grove=格罗夫
hollow=霍洛
ridge=里奇
cross=克罗斯
point=波因特
harbor=哈伯
bay=贝
island=艾兰
hills=希尔斯
ridge=里奇
forest=福里斯特
lake=莱克
glen=格伦
dell=德尔
rock=罗克
sand=桑德
star=斯塔
sun=桑
moon=穆恩
sky=斯凯
rain=雷恩
storm=斯托姆
snow=斯诺
frost=弗罗斯特
ice=艾斯
fire=法尔
flame=弗雷姆
ash=阿什
coal=科尔
iron=艾恩
steel=斯蒂尔
gold=戈尔德
silver=西尔弗
bronze=布朗兹
copper=科珀
fox=福克斯
wolf=沃尔夫
bear=贝尔
hawk=霍克
raven=雷文
crow=克罗
eagle=伊格尔
lion=莱昂
tiger=泰格
dragon=德拉贡
knight=奈特
lord=洛德
lady=莱迪
prince=普林斯
duke=杜克
baron=巴伦
earl=厄尔
rose=罗丝
lily=莉莉
violet=维奥莱特
iris=艾里斯
daisy=黛西
poppy=波比
ivy=艾薇
holly=霍莉
fern=弗恩
heather=希瑟
willow=威洛
jade=杰德
ruby=鲁比
pearl=珀尔
amber=安布尔
crystal=克里斯特尔
jewel=朱厄尔
hope=霍普
faith=费思
grace=格蕾丝
joy=乔伊
mercy=默西
glory=格洛丽
honor=昂纳
sunny=桑尼
dawn=道恩
dusk=达斯克
night=奈特
day=戴
morning=莫宁
evening=伊夫宁
winter=温特
summer=萨默
autumn=奥特姆
april=阿普丽尔
june=琼
may=梅
january=贾纽埃里
august=奥古斯特
# —— 常见英文名补齐（高频表优先于音译规则，保证「像人名」而不是音节的机械拼接）——
abigail=阿比盖尔
abraham=亚伯拉罕
abram=亚伯兰
abbey=阿比
abbie=阿比
abby=阿比
ace=艾斯
ada=艾达
adachi=阿达奇
achim=阿希姆
adrian=阿德里安
adriana=阿德里亚娜
agnes=阿格尼丝
aiden=艾丹
alan=艾伦
albert=阿尔伯特
alberta=艾伯塔
alexander=亚历山大
alexandra=亚历山德拉
alexei=阿列克谢
alexis=亚历克西斯
alfred=阿尔弗雷德
alice=爱丽丝
alicia=艾丽西亚
alison=艾莉森
allan=阿伦
allen=艾伦
allison=艾莉森
alvin=阿尔文
amanda=阿曼达
amelia=阿米莉亚
amy=艾米
andrea=安德烈娅
andrew=安德鲁
andy=安迪
angela=安吉拉
angelica=安吉莉卡
angus=安格斯
anita=安妮塔
ann=安
anna=安娜
anne=安妮
annette=安妮特
annie=安妮
anthony=安东尼
anton=安东
antonio=安东尼奥
archibald=阿奇博尔德
arizona=亚利桑那
arnold=阿诺德
arthur=亚瑟
audrey=奥黛丽
austin=奥斯汀
barbara=芭芭拉
barry=巴里
beatrice=比阿特丽斯
benjamin=本杰明
bernard=伯纳德
bertha=伯莎
beth=贝丝
betsy=贝琪
betty=贝蒂
beverly=贝弗莉
bill=比尔
billy=比利
bob=鲍勃
bobby=鲍比
bonnie=邦妮
bradley=布拉德利
brandon=布兰登
brenda=布伦达
brian=布莱恩
bruce=布鲁斯
bryan=布赖恩
caleb=凯莱布
calvin=卡尔文
cameron=卡梅伦
carl=卡尔
carla=卡拉
carlos=卡洛斯
carmen=卡门
carol=卡罗尔
caroline=卡罗琳
carrie=卡丽
casey=凯西
catherine=凯瑟琳
cecil=塞西尔
cecilia=塞西莉亚
charles=查尔斯
charlie=查利
charlotte=夏洛特
cheryl=谢里尔
chester=切斯特
chloe=克洛伊
chris=克里斯
christian=克里斯蒂安
christina=克里斯蒂娜
christine=克里斯汀
christopher=克里斯托弗
cindy=辛迪
claire=克莱尔
clara=克拉拉
clarence=克拉伦斯
claude=克劳德
claudia=克劳迪娅
clifford=克利福德
clint=克林特
clyde=克莱德
cody=科迪
colin=科林
connie=康妮
connor=康纳
constance=康斯坦丝
craig=克雷格
curtis=柯蒂斯
cynthia=辛西娅
daisy=黛西
dale=戴尔
daniel=丹尼尔
danielle=丹妮尔
danny=丹尼
darcy=达西
darlene=达琳
darrell=达雷尔
darryl=达里尔
dave=戴夫
david=大卫
dawn=道恩
dean=迪恩
debbie=黛比
deborah=黛博拉
debra=黛布拉
dennis=丹尼斯
derek=德里克
derrick=德里克
diana=戴安娜
diane=黛安
dick=迪克
dolores=多洛雷斯
donald=唐纳德
donna=唐娜
doris=多丽丝
dorothy=多萝西
doug=道格
douglas=道格拉斯
duncan=邓肯
dustin=达斯汀
dwayne=德韦恩
dwight=德怀特
earl=厄尔
eddie=埃迪
edgar=埃德加
edith=伊迪丝
edmund=埃德蒙
edward=爱德华
edwin=埃德温
eileen=艾琳
elaine=伊莱恩
eleanor=埃莉诺
elena=埃琳娜
eli=伊莱
elias=伊莱亚斯
elijah=以利亚
elizabeth=伊丽莎白
ella=埃拉
ellen=埃伦
elliot=埃利奥特
elliott=埃利奥特
elsa=艾尔莎
elvis=埃尔维斯
emily=艾米莉
emma=埃玛
emmanuel=伊曼纽尔
eric=埃里克
erica=埃丽卡
erik=埃里克
erin=埃琳
ernest=欧内斯特
esther=埃丝特
ethel=埃塞尔
eugene=尤金
eva=伊娃
evan=埃文
evelyn=伊夫琳
ezekiel=伊齐基尔
faith=费思
felix=费利克斯
fernando=费尔南多
florence=弗洛伦斯
floyd=弗洛伊德
frances=弗朗西丝
francis=弗朗西斯
francisco=弗朗西斯科
frank=弗兰克
franklin=富兰克林
fred=弗雷德
frederick=弗雷德里克
gabriel=加布里埃尔
gail=盖尔
gary=加里
gene=吉恩
geoffrey=杰弗里
george=乔治
gerald=杰拉尔德
geraldine=杰拉尔丁
gilbert=吉尔伯特
gladys=格拉迪斯
glen=格伦
glenda=格伦达
glenn=格伦
gloria=格洛丽亚
gordon=戈登
grace=格蕾丝
gregory=格雷戈里
guy=盖伊
hailey=海莉
haley=海莉
hannah=汉娜
harold=哈罗德
harriet=哈丽雅特
harry=哈里
harvey=哈维
hazel=黑兹尔
heather=希瑟
hector=赫克托
helen=海伦
henry=亨利
herbert=赫伯特
herman=赫尔曼
hilda=希尔达
holly=霍莉
howard=霍华德
hugh=休
ian=伊恩
ida=艾达
irene=艾琳
irving=欧文
isaac=艾萨克
isabel=伊莎贝尔
isabella=伊莎贝拉
ivan=伊万
jack=杰克
jackie=杰基
jacob=雅各布
jacqueline=杰奎琳
jaime=杰米
jake=杰克
james=詹姆斯
jamie=杰米
jane=简
janet=珍妮特
janice=贾妮丝
jared=贾里德
jason=贾森
javier=哈维尔
jay=杰伊
jean=琼
jeanette=珍妮特
jeanne=珍妮
jeff=杰夫
jeffrey=杰弗里
jennifer=珍妮弗
jenny=珍妮
jeremy=杰里米
jerome=杰罗姆
jerry=杰里
jesse=杰西
jessica=杰西卡
jesus=赫苏斯
jill=吉尔
jim=吉姆
jimmy=吉米
joan=琼
joanne=乔安妮
joe=乔
joel=乔尔
joey=乔伊
john=约翰
johnny=约翰尼
jonathan=乔纳森
jordan=乔丹
jose=何塞
joseph=约瑟夫
joshua=乔舒亚
joyce=乔伊斯
juan=胡安
judith=朱迪思
judy=朱迪
julia=朱莉娅
julian=朱利安
julie=朱莉
julius=尤利乌斯
justin=贾斯廷
karen=卡伦
kate=凯特
katherine=凯瑟琳
kathleen=凯瑟琳
kathryn=凯瑟琳
kathy=凯茜
katie=凯蒂
katrina=卡特里娜
keith=基思
kelly=凯莉
ken=肯
kenneth=肯尼思
kevin=凯文
kim=金
kimberly=金伯利
kirk=柯克
kristen=克里斯滕
kristin=克里斯汀
kyle=凯尔
lance=兰斯
larry=拉里
laura=劳拉
lauren=劳伦
laurie=劳丽
lawrence=劳伦斯
lee=李
leo=利奥
leon=莱昂
leonard=伦纳德
leroy=勒鲁瓦
leslie=莱斯利
lewis=刘易斯
lillian=莉莲
lily=莉莉
linda=琳达
lindsay=林赛
lisa=莉萨
lloyd=劳埃德
lois=洛伊丝
loretta=洛蕾塔
lori=洛丽
louis=路易斯
louise=路易丝
lucas=卢卡斯
lucy=露西
luis=路易斯
luke=卢克
luther=路德
lydia=莉迪亚
lynn=琳
mabel=梅布尔
mack=麦克
madison=麦迪逊
maggie=玛吉
malcolm=马尔科姆
mandy=曼迪
manuel=曼努埃尔
marc=马克
marcel=马塞尔
marcia=马西娅
marco=马尔科
marcus=马库斯
margaret=玛格丽特
maria=玛丽亚
marian=玛丽安
marie=玛丽
marilyn=玛丽莲
marion=玛丽昂
marjorie=玛乔丽
mark=马克
marlene=玛琳
marsha=玛莎
martha=玛莎
martin=马丁
marty=马蒂
marvin=马文
mary=玛丽
mason=梅森
matthew=马修
maureen=莫琳
maurice=莫里斯
max=马克斯
maxine=玛克辛
megan=梅甘
melanie=梅拉妮
melissa=梅利莎
melvin=梅尔文
meredith=梅雷迪思
mia=米娅
micah=迈卡
michael=迈克尔
michelle=米歇尔
mickey=米基
miguel=米格尔
mike=迈克
mildred=米尔德里德
milton=米尔顿
miranda=米兰达
miriam=米丽娅姆
molly=莫莉
monica=莫妮卡
morris=莫里斯
murray=默里
myra=迈拉
myron=迈伦
nancy=南希
naomi=娜奥米
natalie=纳塔莉
nathan=内森
nathaniel=纳撒尼尔
neil=尼尔
nelson=纳尔逊
nicholas=尼古拉斯
nick=尼克
nicole=妮科尔
nina=尼娜
noah=诺亚
noel=诺埃尔
nora=诺拉
norma=诺玛
norman=诺曼
olga=奥尔加
olive=奥莉芙
oliver=奥利弗
olivia=奥利维娅
omar=奥马尔
ophelia=奥菲莉亚
oscar=奥斯卡
otis=奥蒂斯
owen=欧文
pablo=巴勃罗
pamela=帕梅拉
patricia=帕特里夏
patrick=帕特里克
patsy=帕齐
patti=帕蒂
paul=保罗
paula=葆拉
pauline=波利娜
pearl=珀尔
peggy=佩吉
penny=彭妮
percy=珀西
perry=佩里
peter=彼得
phil=菲尔
philip=菲利普
phillip=菲利普
phyllis=菲利斯
rachel=雷切尔
ralph=拉尔夫
ramon=拉蒙
randall=兰德尔
randolph=伦道夫
randy=兰迪
raquel=拉奎尔
raul=劳尔
ray=雷
raymond=雷蒙德
rebecca=丽贝卡
regina=雷吉娜
reginald=雷金纳德
rene=勒内
rex=雷克斯
rhonda=朗达
ricardo=里卡多
richard=理查德
rick=里克
ricky=里基
rita=丽塔
robert=罗伯特
roberta=罗伯塔
roberto=罗伯托
robin=罗宾
rochelle=罗谢尔
roderick=罗德里克
rodney=罗德尼
roger=罗杰
roland=罗兰
ron=罗恩
ronald=罗纳德
ronda=朗达
rosa=罗莎
rose=罗丝
rosemary=罗斯玛丽
ross=罗斯
roxanne=罗克珊
roy=罗伊
ruby=鲁比
rudolph=鲁道夫
russell=拉塞尔
ruth=露丝
ryan=瑞安
sabrina=萨布丽娜
sally=萨莉
salvador=萨尔瓦多
sam=萨姆
samantha=萨曼莎
samuel=塞缪尔
sandra=桑德拉
sandy=桑迪
sara=萨拉
sarah=萨拉
sergio=塞尔吉奥
seth=塞思
shane=沙恩
shannon=香农
sharon=莎伦
sheila=希拉
shelby=谢尔比
shelley=谢莉
sherri=谢丽
sherry=谢里
shirley=雪莉
sidney=西德尼
simon=西蒙
sophia=索菲娅
sophie=索菲
stacy=斯泰茜
stanley=斯坦利
stella=斯特拉
stephanie=斯蒂芬妮
stephen=斯蒂芬
steve=史蒂夫
steven=史蒂文
stewart=斯图尔特
stuart=斯图尔特
sue=苏
susan=苏珊
susie=苏茜
suzanne=苏珊娜
sylvia=西尔维娅
tamara=塔玛拉
tammy=塔米
tanya=坦尼娅
tara=塔拉
ted=特德
teresa=特蕾莎
terrance=特伦斯
terrence=特伦斯
terry=特里
theodore=西奥多
theresa=特蕾莎
thomas=托马斯
tiffany=蒂法尼
tim=蒂姆
timothy=蒂莫西
tina=蒂娜
todd=托德
tom=汤姆
tommy=汤米
tony=托尼
tracy=特蕾西
travis=特拉维斯
trevor=特雷弗
tricia=特里西娅
tyler=泰勒
valerie=瓦莱丽
vanessa=瓦妮莎
vera=薇拉
vernon=弗农
veronica=维罗妮卡
victor=维克托
victoria=维多利亚
vince=文斯
vincent=文森特
viola=维奥拉
violet=维奥莱特
virginia=弗吉尼娅
vivian=薇薇安
wade=韦德
walter=沃尔特
warren=沃伦
wayne=韦恩
wendy=温迪
wesley=韦斯利
whitney=惠特尼
willard=威拉德
william=威廉
willie=威利
wilson=威尔逊
winifred=威妮弗蕾德
winston=温斯顿
yolanda=约兰达
yvonne=伊冯
zachary=扎卡里
aaron=阿伦
acacia=阿卡西亚
'@ -split "`r?`n" | Where-Object { $_ -match '=' }

foreach ($pair in $highFreqPairs) {
    $kv = $pair.Split('=', 2)
    if ($kv.Count -eq 2 -and -not $HIGH_FREQ.ContainsKey($kv[0])) {
        $HIGH_FREQ[$kv[0]] = $kv[1]
    }
}

# =====================================================================
# 2. 音节表（最长匹配优先，所以按长度从长到短排序）
# =====================================================================
function New-SyllableTable {
    $pairs = @'
sch=什
tch=奇
tch=奇
sh=什
ch=奇
th=斯
ph=夫
wh=沃
gh=格
ck=克
ng=恩
qu=夸
kn=恩
wr=沃
mb=姆
tion=申
sion=申
cial=沙尔
ture=彻
ous=厄斯
ing=英
ight=艾特
augh=奥
ough=奥
eigh=艾
ee=伊
ea=伊
oo=乌
ou=奥
ow=奥
ai=艾
ay=艾
ei=艾
ey=艾
oa=欧
oe=欧
oi=奥伊
oy=奥伊
au=奥
aw=奥
ue=尤
ui=尤伊
ie=伊
yo=约
ya=亚
ye=耶
yu=尤
ba=巴
be=贝
bi=比
bo=博
bu=布
by=比
ca=卡
ce=塞
ci=西
co=科
cu=库
cy=西
da=达
de=德
di=迪
do=多
du=杜
dy=迪
fa=法
fe=费
fi=菲
fo=福
fu=富
fy=菲
ga=加
ge=格
gi=吉
go=戈
gu=古
gy=吉
ha=哈
he=赫
hi=希
ho=霍
hu=胡
hy=希
ja=贾
je=杰
ji=吉
jo=乔
ju=朱
jy=吉
ka=卡
ke=凯
ki=基
ko=科
ku=库
ky=基
la=拉
le=莱
li=利
lo=洛
lu=卢
ly=利
ma=马
me=梅
mi=米
mo=莫
mu=穆
my=米
na=纳
ne=内
ni=尼
no=诺
nu=努
ny=尼
pa=帕
pe=佩
pi=皮
po=波
pu=普
py=皮
ra=拉
re=雷
ri=里
ro=罗
ru=鲁
ry=里
sa=萨
se=塞
si=西
so=索
su=苏
sy=西
ta=塔
te=特
ti=蒂
to=托
tu=图
ty=蒂
va=瓦
ve=维
vi=维
vo=沃
vu=武
vy=维
wa=瓦
we=韦
wi=威
wo=沃
wu=武
wy=威
za=扎
ze=泽
zi=齐
zo=佐
zu=祖
zy=齐
a=阿
e=埃
i=伊
o=奥
u=乌
y=伊
b=布
c=克
d=德
f=夫
g=格
h=赫
j=杰
k=克
l=尔
m=姆
n=恩
p=普
q=库
r=尔
s=斯
t=特
v=维
w=沃
x=克斯
z=兹
'@ -split "`r?`n" | Where-Object { $_ -match '=' }

    $table = New-Object 'System.Collections.Generic.List[object]'
    foreach ($pair in $pairs) {
        $kv = $pair.Split('=', 2)
        if ($kv.Count -eq 2) {
            $table.Add([pscustomobject]@{ Key = $kv[0]; Value = $kv[1] })
        }
    }
    # 最长优先，保证 ee 先于 e、ch 先于 c
    $table | Sort-Object -Property @{ Expression = { $_.Key.Length }; Descending = $true }
}

$SYL = New-SyllableTable

# =====================================================================
# 2.5 预处理与词尾规则
# =====================================================================
# 折叠双写字母：英语里 bb/dd/ll/ss 等双写在读音上等于单写，
# 不折叠会拆成两个音节（Abbey 的 bb 曾译成「阿布贝伊」）。
$DOUBLE_FOLD = @('aa', 'bb', 'cc', 'dd', 'ff', 'gg', 'hh', 'ii', 'kk', 'll', 'mm', 'nn', 'pp', 'rr', 'ss', 'tt', 'uu', 'vv', 'ww', 'xx', 'zz')
# ee / oo 保留语义（一个发「伊」，一个发「乌」），不折叠。

function Normalize-Word([string]$w) {
    $r = $w
    foreach ($d in $DOUBLE_FOLD) {
        $single = $d.Substring(0, 1)
        while ($r.Contains($d)) { $r = $r.Replace($d, $single) }
    }
    # 撇号/句点/数字直接去掉（O'Brien -> OBrien 的 O 会并入音节）
    $r = [regex]::Replace($r, "[^a-z]", '')
    return $r
}

# 词尾规则：按 Key 长度降序匹配，命中则「主干音译 + 尾部固定译法」。
# 这些是英语名字尾最常见的读法，比逐音节拼更接近真人名字。
$TAILS = @(
    [pscustomobject]@{ Key = 'ious'; Value = '厄斯' }
    [pscustomobject]@{ Key = 'ius'; Value = '乌斯' }
    [pscustomobject]@{ Key = 'eas'; Value = '亚斯' }
    [pscustomobject]@{ Key = 'les'; Value = '勒斯' }
    [pscustomobject]@{ Key = 'nes'; Value = '尼斯' }
    [pscustomobject]@{ Key = 'res'; Value = '雷斯' }
    [pscustomobject]@{ Key = 'son'; Value = '森' }
    [pscustomobject]@{ Key = 'ton'; Value = '顿' }
    [pscustomobject]@{ Key = 'ley'; Value = '利' }
    [pscustomobject]@{ Key = 'ell'; Value = '尔' }
    [pscustomobject]@{ Key = 'ill'; Value = '尔' }
    [pscustomobject]@{ Key = 'ory'; Value = '里' }
    [pscustomobject]@{ Key = 'ery'; Value = '里' }
    [pscustomobject]@{ Key = 'ina'; Value = '娜' }
    [pscustomobject]@{ Key = 'ita'; Value = '塔' }
    [pscustomobject]@{ Key = 'ola'; Value = '拉' }
    [pscustomobject]@{ Key = 'ola'; Value = '拉' }
    [pscustomobject]@{ Key = 'ina'; Value = '娜' }
    [pscustomobject]@{ Key = 'ium'; Value = '乌姆' }
    [pscustomobject]@{ Key = 'an'; Value = '恩' }
    [pscustomobject]@{ Key = 'en'; Value = '恩' }
    [pscustomobject]@{ Key = 'on'; Value = '恩' }
    [pscustomobject]@{ Key = 'in'; Value = '因' }
    [pscustomobject]@{ Key = 'ar'; Value = '尔' }
    [pscustomobject]@{ Key = 'er'; Value = '尔' }
    [pscustomobject]@{ Key = 'or'; Value = '尔' }
    [pscustomobject]@{ Key = 'ir'; Value = '尔' }
    [pscustomobject]@{ Key = 'ur'; Value = '尔' }
    [pscustomobject]@{ Key = 'ey'; Value = '伊' }
    [pscustomobject]@{ Key = 'ie'; Value = '伊' }
    [pscustomobject]@{ Key = 'y'; Value = '伊' }
    [pscustomobject]@{ Key = 'ia'; Value = '亚' }
    [pscustomobject]@{ Key = 'a'; Value = '娅' }
    [pscustomobject]@{ Key = 'e'; Value = '' }   # 词尾静默 e：Ace -> 艾斯、Clare -> 克莱尔
    [pscustomobject]@{ Key = 'h'; Value = '' }   # Sarah/Adah 一类的静默 h
)

function Convert-Stem([string]$w) {
    $sb = New-Object System.Text.StringBuilder
    $i = 0
    $len = $w.Length
    while ($i -lt $len) {
        $matched = $false
        foreach ($s in $SYL) {
            $k = $s.Key
            if ($k.Length -gt ($len - $i)) { continue }
            if ($w.Substring($i, $k.Length) -eq $k) {
                [void]$sb.Append($s.Value)
                $i += $k.Length
                $matched = $true
                break
            }
        }
        if (-not $matched) { $i++ }
    }
    $out = $sb.ToString()
    if ([string]::IsNullOrWhiteSpace($out)) { return $null }
    return $out
}

function Convert-Word([string]$word) {
    $w = $word.ToLowerInvariant()
    if ($HIGH_FREQ.ContainsKey($w)) { return $HIGH_FREQ[$w] }

    $n = Normalize-Word $w
    if ($n.Length -eq 0) { return $null }
    if ($HIGH_FREQ.ContainsKey($n)) { return $HIGH_FREQ[$n] }

    # 词尾优先：主干必须非空，否则退回整词音译
    foreach ($t in $TAILS) {
        if ($n.Length -gt $t.Key.Length -and $n.EndsWith($t.Key)) {
            $stem = $n.Substring(0, $n.Length - $t.Key.Length)
            $stemZh = Convert-Stem $stem
            if ($stemZh) { return ($stemZh + $t.Value) }
        }
    }
    return (Convert-Stem $n)
}

function Convert-Name([string]$name) {
    if ([string]::IsNullOrWhiteSpace($name)) { return $null }
    $trimmed = $name.Trim()
    # 整词命中优先（人名整体译法比逐音节准，例如 Smith 不能逐音节拆）
    $whole = $trimmed.ToLowerInvariant()
    if ($HIGH_FREQ.ContainsKey($whole)) { return $HIGH_FREQ[$whole] }

    $parts = $trimmed -split '[\s\-]+'
    $out = New-Object 'System.Collections.Generic.List[string]'
    foreach ($p in $parts) {
        $conv = Convert-Word $p
        if ($conv) { $out.Add($conv) }
    }
    if ($out.Count -eq 0) { return $null }
    return ($out -join '')
}

# =====================================================================
# 3. 载入人工精翻词典
# =====================================================================
function Load-HandDictionary([string]$dir) {
    $dict = @{}
    if (-not (Test-Path -LiteralPath $dir)) { return $dict }
    foreach ($csv in (Get-ChildItem -LiteralPath $dir -Filter '*.csv' -File)) {
        # 只把人工精翻文件当词典；引擎产物（*_auto.csv）绝不能回流，否则会固化成"人工"译文
        if ($csv.Name -like '*_auto.csv') { continue }
        foreach ($line in [System.IO.File]::ReadAllLines($csv.FullName)) {
            $t = $line.Trim()
            if ($t.Length -eq 0 -or $t.StartsWith('#')) { continue }
            $idx = $t.IndexOf(',')
            if ($idx -le 0) { continue }
            $k = $t.Substring(0, $idx).Trim()
            $v = $t.Substring($idx + 1).Trim()
            if ($k.Length -gt 0 -and $v.Length -gt 0 -and -not $dict.ContainsKey($k)) {
                $dict[$k] = $v
            }
        }
    }
    return $dict
}

$hand = Load-HandDictionary $DictDir
Write-Host ("[音译] 已载入人工精翻词典 {0} 条（来自 {1}）" -f $hand.Count, $DictDir)

if (-not (Test-Path -LiteralPath $OutputDir)) {
    [void](New-Item -ItemType Directory -Path $OutputDir -Force)
}

# =====================================================================
# 4. 逐文件处理
# =====================================================================
$totalRows = 0
$handRows = 0
$engineRows = 0
$skippedRows = 0

foreach ($file in $Files) {
    $path = Join-Path $KeysDir $file
    if (-not (Test-Path -LiteralPath $path)) {
        Write-Warning ("[音译] 缺少 key 清单：{0}" -f $path)
        continue
    }

    $lines = [System.IO.File]::ReadAllLines($path)
    $outName = [System.IO.Path]::GetFileNameWithoutExtension($file) + '_auto.csv'
    $outPath = Join-Path $OutputDir $outName
    $sb = New-Object System.Text.StringBuilder

    $fileHand = 0
    $fileEngine = 0
    $fileSkip = 0

    foreach ($raw in $lines) {
        $key = $raw.Trim()
        if ($key.Length -eq 0) { continue }
        $totalRows++

        if ($hand.ContainsKey($key)) {
            [void]$sb.AppendLine($key + ',' + $hand[$key])
            $fileHand++
            continue
        }

        $converted = Convert-Name $key
        if ($converted) {
            [void]$sb.AppendLine($key + ',' + $converted)
            $fileEngine++
            if ($Preview -gt 0 -and $fileEngine -le $Preview -and $file -eq $Files[0]) {
                Write-Host ("  {0,-22} -> {1}" -f $key, $converted)
            }
        }
        else {
            $fileSkip++
        }
    }

    # 输出为 UTF-8 无 BOM（游戏侧读取用，CSV 不需要 BOM）
    $utf8NoBom = New-Object System.Text.UTF8Encoding $false
    [System.IO.File]::WriteAllText($outPath, $sb.ToString(), $utf8NoBom)

    Write-Host ("[音译] {0}：人工 {1} / 引擎 {2} / 跳过 {3} -> {4}" -f $file, $fileHand, $fileEngine, $fileSkip, $outName)

    $handRows += $fileHand
    $engineRows += $fileEngine
    $skippedRows += $fileSkip
}

Write-Host ''
Write-Host ("[音译] 合计 {0} 行：人工命中 {1}，引擎生成 {2}，跳过 {3}" -f $totalRows, $handRows, $engineRows, $skippedRows)
