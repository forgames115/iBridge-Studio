# iBridge Studio 6.25 pre Windows


## Novinky 6.25

- Change Name a Change Bio: pri kazdom rucne spustenom kroku uloz vlastny text priamo do pola (meno 30 a bio 150 znakov). Stare TXT nastavenia zostavaju ako zaloha pri prazdnom poli. Samostatne tlacidlo a rucne spusteny krok s ocakavanym username. Username sa nemeni; automaticke ulozenie iba pri overenom editore a texte. Pri neoverenej obrazovke alebo obmedzeni sa zastavi.

## Novinky 6.24

- Change Bio: samostatne tlacidlo na jednom iPhone a krok rucne spusteneho postupu s ocakavanym username. TXT ma jedno bio na riadok. Aplikacia overi vlastny profil, editor a presny text pred ulozenim. Pri neoverenom vysledku neopakuje ulozenie. Test bez publikovania tento krok preskoci.

## Novinky 6.23
- IG Dashboard: ciselne udaje a username z vlastneho profilu pri rucnom tlacidle Profil; ulozenie lokalnej historie, percenta za 1/7/30 dni, odkazy na profil v prehliadaci. Chybajuce a neoverene udaje sa nezapisuju; rucny zapis je dostupny.

## Novinky 6.22

- V planovaci mozes vybrat skupinu ulozenych publikacnych postupov pre jeden iPhone a kontajner. Kazdy termin vyberie jeden variant. Zdroje captionov a medii sa urcuju podla jeho nazvu; skupiny nepodporuju automaticke sledovanie a interakcie.
- V Zdrojoch otvor **Story odkazy**. Jeden priamy HTTPS link pre kazdy nazov kontajnera a iPhone sa pouzije po overenom prepnutiu kontajnera. Po premenovani kontajnera v Doritos nacitaj jeho aktualny nazov a nastav link pre tento nazov.
- V editore je aj krok Otvorit profil IG, ktory otvara vlastny profil.

## Novinky 6.21

- **Zdroje:** pravidlá podľa začiatku názvu postupu. Priradiť možno TXT captionov, priečinok videí pre Reel a priečinok fotiek pre Story. V plánovači voľba Automaticky z priečinkov Zdroje vyberie najstaršie voľné médium pri štarte, samostatne pre každý typ. Potvrdený import je zaznamenaný; neoverený import sa neopakuje. PC originál sa po potvrdení a kontrole SHA-256 presunie do Koša len ak nie je potrebný inde.
- **Plánovač:** viac časov pre jeden postup, samostatné priradenie Reel videa a Story fotky, chronologický rozpis a filter kontajnerov. Pri kombinácii médií sa každé prenesie pred príslušným krokom.
- **Zásoby:** počty dostupných položiek a upozornenia pri najviac dvoch položkách alebo chybnom zdroji. **História:** lokálne uložené výsledky, vybrané captiony, odkazy, zariadenia a overené kontajnery. Odoslaný, ale nepotvrdený výsledok sa nepovažuje za potvrdené zverejnenie.
- **Editor:** kontrola pripravenosti, kopírovanie postupu a Test bez publikovania. Test sa zastaví pred prvým možným zverejnením; zvyšné kroky možno otestovať samostatne. Ak importuje médium, testovacia kópia zostane v iPhone, PC originál sa nespotrebuje.
- **Post Reel:** ak je povolené zverejnenie a caption z TXT, prejde overené obrazovky. **Post Story:** podporuje odkaz z TXT, overenie nálepky a potvrdenie pred zdieľaním. Hudba sa nepridáva. Pri neoverenej obrazovke sa postup zastaví. Skutočná verzia Instagramu a výber média vyžadujú skúšku na konkrétnom iPhone.

Aktuálnu zostavu vytvorí src/iBridge-Desktop.cmd alebo src/build.ps1. GitHub Actions zostavuje artefakt z aktuálneho zdrojového kódu. EXE v koreni je stará archívna verzia 5.9, nie aktuálny build.

## Zostavenie a Advanced Touch

Pre verziu 6.25 spusti v priečinku src súbor iBridge-Desktop.cmd. Zostaví aplikáciu, spustí vstavanú kontrolu a po jej úspechu vytvorí EXE na ploche. Pôvodný iBridgeStudio5.exe v koreni patrí k verzii 5.9.

V Nastaveniach otvor Advanced Touch a zapni Náhodnú vizuálnu odozvu. Od a Do nastavujú veľkosť odchýlky v percentách (0 až 30). Každý dotyk má vlastnú veľkosť krúžku, intenzitu výplne a dobu doznievania. Pri vypnutí zostane pevný vzhľad. Pre zobrazenie zapni krúžok dotyku. Tieto vizuálne efekty nemenia vstup do iPhonu.

Plánovač obsahuje týždenný kalendár. Potiahni kartu na deň a potvrď čas. Pri denných postupoch sa presúva začiatok série. Kontrola súbehu na jednom telefóne pracuje s odhadom trvania. Podmienka pri kroku určuje, či ho spustiť alebo preskočiť. Pri výpadku sa obnovuje pripojenie, prerušený postup sa automaticky neopakuje.

## Prílohy pod iPhonom

Pod výberom postupu stlač + Pridať súbor. Vyber jednu alebo viac fotiek či videí. Kliknutím na počet príloh môžeš odobrať jednotlivé položky, krížikom vyprázdniš výber telefónu. Spusti postup cez jeho šípku alebo cez Spustiť vybrané. Každý iPhone čaká na potvrdenie svojich súborov cez iBridge Photos a potom pokračuje vybraným postupom. Pri chybe sa postup na danom telefóne nespustí. Pri chýbajúcom potvrdení skontroluj Fotky pred opakovaním.

Výber platí v aktuálnej relácii. Po potvrdení sa súbor z výberu automaticky odoberie. Po potvrdení posledným cieľovým iPhonom sa pôvodný súbor z pevného disku PC presunie do Koša. iBridge skontroluje obsah podľa SHA-256. Pri chybe, chýbajúcom potvrdení, zmene súboru alebo ďalšom použití v Médiách či aktívnom pláne ho ponechá v PC. Výsledok skontroluj pod telefónom. Kliknutím na počet príloh môžeš súbory odobrať ešte pred štartom bez mazania. Prílohy v Plánovači aj výber v Médiách sú samostatné.

## Odstup ručných posunov na Reels

V Nastaveniach otvor Reels · Odstup posunov a zapni možnosť posúvať ostatné iPhony s odstupom. Pre náhodný odstup zapni pri konkrétnom iPhone Náhodne a nastav Od a Do v sekundách (napríklad 3 a 5). Pri každom ručnom posune sa čas vyberie znova, nezávisle pre každý cieľ. Rovnaké hranice znamenajú pevný čas. Pre režim Poradie vypni Náhodne. Každému pripojenému telefónu zadaj 1 až 16 hodnôt v sekundách od 0 do 30. Použi bodkočiarku medzi časmi, napríklad 1; 2; 1,5. Hodnoty sa opakujú v zadanom poradí. Ulož ich a na dashboarde zapni Spoločné gestá. Predvolene je odstup vypnutý.

Na vybraných telefónoch otvor verejnú kartu Reels v tmavom režime. Hlavný je vždy iPhone pod myšou. Koliesko alebo krátky zvislý ťah začína pri kurzore. Po uvoľnení myši program krátky ťah predĺži podľa veľkosti displeja. Pri zapnutom odstupe dostane každý ďalší iPhone vlastný malý posun dráhy, ktorý si ponechá po celý čas zapnutia skupiny. Dĺžka ťahu sa na každom vedľajšom iPhone mierne zmení po 4 až 15 dokončených posunoch.

Rýchle posuny čakajú v poradí. Esc, nová akcia Instagramu alebo vypnutie spoločných gest zruší čakajúce posuny. Pred dotykom sa kontroluje spodná lišta Reels. Pri prechode medzi kartami program krátko počká na obraz. Ak Reels nerozpozná, čakajúci posun vynechá.

Profil, Post reel a Post story v spoločnej lište zachovajú skupinu. Pri Story vyberáš médium na každom telefóne osobitne. Zatvor výber alebo editor na všetkých telefónoch a klikni na spoločné Reels watch. Ak sa na Reels vrátiš ručne na každom iPhone, spoločné gestá aj pôvodné odstupy sa obnovia po rozpoznaní Reels na všetkých vybraných obrazovkách.

## Plánovač vedľa Postupov

Ulož si pre každý iPhone vlastný postup. Príklad krokov je Popidu → Doritos Legacy → Kontajner → Domov → Instagram → Sledovanie Reels. Sledovanie otvorí kartu samo. Samostatný starší krok Otvoriť Reels môže vyžadovať kalibráciu. Na ďalší čas s iným kontajnerom ulož kópiu pod iným názvom.

V Plánovači vyber telefón, postup a budúci čas podľa hodín Windows. Každý postup môže mať viac termínov, jednorazovo alebo denne. Voliteľný rozptyl pridáva 0 až zadaný počet minút v rámci dňa. V prehľade vidíš konkrétny čas. Zmeny sledovania sa uložia do postupu. Prílohy nechaj v PC na pôvodnom mieste. Pred prvým krokom ich prijme iBridge Photos. Pri chybe prenosu postup nepokračuje.

Nechaj počítač bdelý, Studio spustené a telefóny pripojené, odomknuté a online. Zvukové upozornenie hrá na PC. Hlasitosť videí nastav na telefónoch. Rôzne iPhony pracujú súčasne. Pri obsadení toho istého telefónu po viac ako dvoch minútach môže termín prepadnúť.

## Instagram a Reels

Na iPhone 12 Pro, 8 a 8 Plus použi tmavý režim, zvislú obrazovku a Instagram so spodnou lištou. Pri vypnutých spoločných gestách môžeš spúšťať akcie nezávisle na viacerých telefónoch. Pri zapnutých gestách použi horný panel skupiny. V Postupoch pridaj za Otvoriť Instagram cez + Krok jednu z možností.

- **Post reel** otvorí profil a tvorbu Reelu. Ak je v kroku povolené zverejnenie, používa zvolený TXT captionov a overuje výsledok; Test bez publikovania zastaví pred posledným klikom.
- **Post story** otvorí profil → + → Story/Príbeh. Zastaví sa pri výbere média. Fotku alebo video si vyberáš sám.

Pokračovanie závisí od rozpoznania ovládacích prvkov. Pokračovať alebo Continue sa potvrdzuje až po opakovanom rozpoznaní dialógu vrátane oboch ďalších možností. Názov účtu sa tým neoveruje.

Pri Reels watch nastav trvanie, rozsah sekúnd, šancu na štyri krátke preskoky, dlhšie sledovanie a prechod cez Lupu. Percento pozretia je odhad z viditeľného ukazovateľa videa. Ak chýba, platia sekundy. Pri zmene rozloženia sa môže sledovanie zastaviť. Zastav ho cez Esc. Krúžok ukazuje miesto dotyku bez vibrácií. Pri Reels watch aj v kroku Sledovanie Reels môžeš zapnúť Randomizácia double tap. Nastav rozsah, napríklad 10 až 30 sekúnd, a percentuálnu šancu. Každý telefón vyberá čas aj miesto blízko stredu samostatne. Dvojité ťuknutie môže dať videu like. Predvolene je vypnuté.

## Popidu a čas medzi krokmi

V Postupoch vyber iPhone, zvoľ Kliknúť na Popidu a stlač Pridať krok. Ikona musí byť na ploche s viditeľným názvom Popidu. Program ju hľadá na konkrétnom iPhone a pred dotykom ju overí ešte raz. Pri nejasnom výsledku postup zastaví. Krok vykoná jeden dotyk. Výsledok skratky nekontroluje.

Pri každom kroku, za ktorým nasleduje ďalší, vyber čas vpravo. Hneď znamená bez pridanej pauzy po dokončení kroku. Po 5 s a Po 10 s počkajú zvolený čas. K dispozícii sú aj ďalšie intervaly. Čakanie sa presúva spolu s krokom a uloží sa cez Uložiť alebo Uložiť ako nový. Pri poslednom kroku ani pri teste jediného kroku sa neuplatní. Staršie postupy predvolene pokračujú hneď. Zastavenie preruší aj odpočet.

## Plynulejšie ovládanie

Po aktualizácii zatvor pôvodné okno a program znova spusti. Vľavo hore sa zobrazí STUDIO 5.9. V Nastaveniach nechaj pre rýchly prenos zapnutý 16-bitový režim. Druhý režim používa 32-bitový obraz s väčším objemom prenášaných dát. Program vyberá veľkosť náhľadu podľa viditeľnej plochy, pri automatizácii zachováva detail na čítanie textu. Skryté panely šetria vykresľovanie a zachovávajú spojenie.

V hlavnom menu sú Postupy, Médiá, Filza a Nastavenia. Kombinovanú akciu nájdeš v Médiách. Pred jej spustením vyber na dashboarde telefóny aj ich postupy.

## Prvé spustenie

1. Zavri staré Studio a Chain. Spusť iBridgeStudio5.exe. Pri prvom pripojení Studio 5 preberie podporované nastavenia pre daný telefón zo staršieho priečinka iBridgeStudio3. Pôvodné súbory ostanú zachované a importované časovače budú vypnuté.
2. Pripoj odomknuté iPhony dátovým káblom, potvrď dôveru počítaču a zapni TrollVNC. Program zobrazuje živé obrazovky. Ak treba, zadaj heslo VNC v Nastaveniach a obnov USB.
3. Na plochu každého telefónu daj samostatné ikony Doritos Legacy a Instagram. Pri importe médií potrebuješ aj iBridge Photos a povolenie pridávať do Fotiek. Pracuj s telefónmi na výšku. V Instagrame sa prihlás ručne.

## Uloženie a spustenie

1. Stlač ceruzku na paneli telefónu alebo vyber Postupy. Skontroluj názov telefónu vľavo hore. V Doritos Legacy otvor Containers a v editore klikni na Načítať z iPhonu. Zoznam pochádza z obrazovky tohto iPhonu. Ak sa názvy zmenia, obnov ho znova.
2. Vyber kontajner pre šablónu a klikni na Použiť šablónu Reels. Poradie je Doritos Legacy → vybraný kontajner → Domov → Instagram → Reels. Pridaj vlastné kroky alebo uprav ich parametre. Poradie zmeníš potiahnutím čísla alebo šípkami. Trojuholník pri kroku ho vykoná na telefóne.
3. Zadaj názov a klikni na Uložiť. Pri ďalšom variante zmeň kontajner **priamo v kroku 02** a klikni na Uložiť ako nový. Pole kontajner pre šablónu slúži na zostavenie šablóny. Každý iPhone má vlastné uložené postupy.
4. Pre každý iPhone najprv otvor domovskú kartu Instagramu. Cez Nastaviť Reels označ stred ikony v spodnej lište. Ručne prejdi na Reels, spusti kalibráciu druhýkrát, zaškrtni voľbu aktívnej ikony a označ ju. Zopakuj po zmene rozloženia alebo vzhľadu Instagramu.
5. Na dashboarde vyber pod každým telefónom jeho postup. Tlačidlo ▶ spúšťa jeden. Spustiť vybrané spúšťa označené postupy paralelne bez súborov. Po dokončení ovládaš telefóny ručne. Krok Sledovanie Reels počas nastaveného času posúva videá automaticky.
6. Zastaviť všetky alebo Esc zastaví postupy a ďalšie prenosy. Práve odosielaný súbor môže ešte dobehnúť. Pri nejasnom výsledku skontroluj obrazovku. Opakovanie chybného kroku vykoná len jeden krok a potom ti vráti ovládanie.

## Fotky a videá

- Otvor Médiá, pridaj súbory, presuň ich myšou alebo vlož cez Ctrl+V. Klikni na políčka v stĺpcoch telefónov. Rozdeliť rovnomerne rozloží súbory medzi dostupné zariadenia. Všetkým priradí súbory všetkým. Skontroluj maticu pred odoslaním.
- **Iba súbory** odošleš cez Odoslať médiá. **Súbory a následný postup** spustíš cez Odoslať a spustiť postupy v hornej časti okna Médiá. Zvoľ postup pre každý označený iPhone a skontroluj súhrn. Telefón bez priradených súborov začne rovno svoj postup. Pri chybe prenosu na jednom telefóne ostatné pokračujú.
- Pri neistom potvrdení skontroluj Fotky pred opätovným zaradením. Opakovať chyby vynechá už potvrdené aj neisté uloženia. Priradenie súborov a stav prenosu platia v otvorenej relácii. Po reštarte skontroluj doručenie pred opätovným odoslaním.
- Podporované sú JPG, JPEG, PNG, HEIC, MOV, MP4 a M4V do 2 147 483 647 bajtov. Dostupnosť miniatúr závisí od kodekov Windows. Filza je samostatný prenos do súborov.

## Panely a spoločné gestá

Potiahni panel za hlavičku, rozmer zmeň v pravom dolnom rohu. Šípka otvorí samostatné okno. Presuň ho za názov na ľubovoľné miesto a zaškrtni **Navrchu**. Tlačidlom **Dashboard** v tomto okne minimalizuješ alebo obnovíš hlavnú obrazovku. Ak necháš hlavný iPhone viditeľný a skupinu zapnutú, ostatné vybrané iPhony prijímajú gestá aj s odstupom na pozadí. V okne zostáva ponuka **IG · Spoločne**. Krížik na samostatnom okne vráti iPhone na dashboard. Mínus panel skryje a Pridať späť ho vráti. Mriežka zarovná viditeľné panely.

Označ aspoň dva iPhony a zapni Spoločné gestá. Obraz si zachová vlastný pomer strán a poloha sa prepočíta z viditeľnej plochy bez čiernych okrajov. Nastavenia umožňujú upraviť odhad horného a dolného pásma pre každý telefón. Pred spoločným dotykom vizuálne skontroluj, že ovládacie prvky sú na zodpovedajúcich miestach. Rozdielne verzie aplikácií môžu mať odlišné rozloženie. Spustenie postupu vypína spoločné gestá.

## Kopírovanie textu

- **PC → iPhone**. Skopíruj text vo Windows, klikni do textového poľa iPhonu a stlač Ctrl+V. Pri spoločných gestách sa text vloží aj na ostatných vybraných telefónoch. Ctrl+Shift+V iba prenesie text do schránky.
- **iPhone → PC**. V Nastaveniach zapni Kopírovať text z iPhonov do schránky Windows a povoľ prenos schránky v TrollVNC. Označ text v iPhone a použi Kopírovať alebo Ctrl+C v jeho okne. Vo Windows ho vlož cez Ctrl+V. Ak iOS požiada o povolenie vložiť text, potvrď ho na telefóne. Pri kopírovaní z viacerých iPhonov sa vo Windows uloží posledný prijatý text.

## Zostavenie a testy

Nepodpísaná zostava pre Windows s .NET Framework 4.x, WPF, Windows Forms, Windows OCR, Apple USB a Python 3.12 s pymobiledevice3 v bežnej používateľskej inštalácii. Nastavenia sa ukladajú do %LOCALAPPDATA%/iBridgeStudio5. Pri prenose na iný počítač treba zabezpečiť tieto závislosti a dôveryhodné USB spojenie.

V priečinku zdrojov spusti v PowerShelli ./build.ps1 a potom python test_all.py. Úplná sada potrebuje aj fyzické iPhony. Samostatné simulácie sú test_wall.py, test_routes.py a test_studio.py. Testovacie obrazce v náhľadoch pochádzajú zo simulátora. Kontroly na reálnych telefónoch čítajú USB identitu a živý obraz vrátane obnovenia a premiestnenia panelu. Nemenia účty ani neodosielajú médiá. Skutočné prepnutie účtu, navigáciu v konkrétnej verzii Instagramu, zhodu dotykov a prijatie videa do Fotiek treba overiť na zvolenom testovacom účte a súbore.


## Meranie výkonu

Po zostavení spusti v priečinku zdrojov python test_perf.py. Test otvorí dashboard s tromi lokálnymi simulátormi, odosiela zábery a zisťuje čas spracovania. Vyššiu snímkovú frekvenciu môžeš nastaviť v PowerShelli cez $env:IBRIDGE_TEST_FPS = 40. Hodnoty ui_frame_ms merajú čas od odoslania lokálnej snímky po priradenie do náhľadu. Meranie paint_ms používa udalosť vykresľovania. tap_ms meria čas od začiatku simulovaného kliknutia po prijatie udalosti lokálnym serverom. P95 znamená, že 95 % vzoriek sa zmestilo do uvedeného času. Výsledky závisia od výkonu počítača a záťaže. Nie je v nich zahrnutá odozva fyzického iPhonu, USB ani monitora.

