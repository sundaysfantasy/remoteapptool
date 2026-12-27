# Ghid de instalare - RemoteApp Tool si RemoteApp Tray

Arhiva de release contine trei programe:

| Program | Unde ruleaza | La ce foloseste |
|---|---|---|
| `RemoteApp Tool.exe` | in VM (guest) | publica aplicatiile ca RemoteApp, genereaza fisierele .rdp, setarile VM-ului (Host Options) |
| `RemoteApp Tray.exe` | pe host | lanseaza aplicatiile din tray, adauga VM-uri si aplicatiile lor, parola salvata per VM, setarile Remote Desktop ale host-ului |
| `RemoteApp Guest.exe` | in VM, ca serviciu Windows | spune tray-ului de pe host ce programe are VM-ul, ce ruleaza in sesiunea ta si in ce stare e VM-ul; doar citeste, nu schimba nimic |

In VM dezarhivezi toata arhiva, nu doar un fisier: RemoteApp Tool instaleaza serviciul din `RemoteApp Guest.exe` de langa el.

---

## 0. Inainte de dezarhivare (VM si host)

1. Click dreapta pe zip > **Properties** > bifeaza **Unblock** > **OK**.
2. Dezarhiveaza intr-un folder in care doar administratorul poate scrie, de exemplu `C:\Program Files\RemoteApp Tool`.

Daca ai sarit pasul 1, Windows arata "Windows protected your PC" la pornire: **More info** > **Run anyway**.

---

## 1. In VM (guest)

### 1.1 Cerinte

- Windows 10/11 **Pro**, Enterprise sau LTSC. Pe Home, RemoteApp nu functioneaza.
- Un cont de utilizator **cu parola**. Remote Desktop nu accepta conturi fara parola.
- Remote Desktop pornit: **Settings > System > Remote Desktop > On**.
- IP-ul VM-ului, de exemplu din `ipconfig` (in VMware, reteaua VMnet8 / NAT).

### 1.2 RDP Wrapper (sesiuni multiple)

Fara wrapper exista o singura sesiune activa in VM:
- toate aplicatiile RemoteApp ruleaza in aceeasi sesiune si merg impreuna fara probleme;
- daca te loghezi in consola VMware, aplicatiile remote se deconecteaza, si invers.

Cu wrapper, consola si aplicatiile remote au fiecare sesiunea lor si pot fi folosite in acelasi timp.

**Instalare wrapper (o singura data pe VM):**

1. In RemoteApp Tool > **Tools > Host Options...** > sectiunea **Multiple sessions (RDP Wrapper)** > **Open rdprrap releases**.
2. Descarca ultimul release rdprrap (acelasi wrapper pe care il instaleaza winpodx) si dezarhiveaza-l.
3. Deschide **Command Prompt ca administrator** in folderul dezarhivat si ruleaza:
   ```
   rdprrap-installer.exe install
   ```
4. Inapoi in **Host Options**:
   - **Use RDP Wrapper**: On (**One session per user** trece singur pe Off);
   - **Save**. Serviciul Remote Desktop reporneste si sesiunile remote deschise se deconecteaza. Daca serviciul nu porneste cu wrapper-ul, se pune inapoi `termsrv.dll` si primesti un mesaj.

**Verificare de compatibilitate** (inainte de instalare, si dupa un update Windows care a oprit sesiunile multiple), din folderul rdprrap, ca administrator:
```
offset-finder.exe --assert-all C:\Windows\System32\termsrv.dll
```
Daca verificarea pica, wrapper-ul nu merge cu acea versiune de `termsrv.dll`: lasa **Use RDP Wrapper** pe Off pana apare un release rdprrap nou. Versiunea `termsrv.dll` e afisata in Host Options.

**Actualizare rdprrap** (un release nou peste cel instalat), in ordinea asta:
1. Host Options > **Use RDP Wrapper**: Off > **Save**.
2. `rdprrap-installer.exe install --force`
3. Host Options > **Use RDP Wrapper**: On > **Save**.

Daca rulezi `install --force` cu wrapper-ul pornit, installer-ul retine wrapper-ul drept DLL original, iar un `uninstall` ulterior lasa Remote Desktop fara DLL. Host Options afiseaza un avertisment in cazul asta.

Pe un VM facut cu winpodx wrapper-ul e deja instalat; in Host Options doar il pornesti sau il opresti.

### 1.3 Prima pornire si Host Options

**La pornirea RemoteApp Tool** programul verifica singur VM-ul. Daca ceva nu e pus cum au nevoie aplicatiile remote, apare fereastra **Set up this computer for remote apps**:

- fiecare schimbare are un comutator, o explicatie cu ce face si randul **Now:** cu ce a gasit;
- lasi pe On ce vrei, treci pe Off ce nu vrei, apoi **Apply**;
- ce ai trecut pe Off nu mai e propus alta data; il gasesti oricand in **Tools > Host Options > Health check**;
- daca o schimbare cere repornirea Windows, esti intrebat la final daca repornesti acum;
- **Not now** inchide fereastra fara nicio schimbare; apare din nou la urmatoarea pornire.

Fereastra apare si dupa ce pui o versiune noua, daca versiunea aduce ceva de schimbat (de exemplu serviciul RemoteApp Guest de actualizat). Pe un VM pe care totul e in regula nu apare nimic.

**Host Options** (RemoteApp Tool > Tools > Host Options...) ramane locul in care vezi si schimbi totul de mana. Butonul **Recommended** readuce setarile recomandate.

**Health check** (sus in fereastra) arata starea reala a VM-ului, citita din Windows, nu pozitia comutatoarelor. Fiecare rand are textul cu ce a gasit si un buton:

| Buton | Inseamna |
|---|---|
| **OK** | randul e in regula |
| **Fix** | nu e cum se recomanda; butonul repara randul pe loc |
| **-** | informativ sau optional, nu e nimic de reparat |

| Rand | Ce verifica | Ce face Fix |
|---|---|---|
| Remote Desktop | conexiunile Remote Desktop sunt permise | le permite |
| RemoteApp Tray entries | Allow any program si intrarile File Explorer si Close session | porneste Allow any program si scrie intrarile |
| RemoteApp Guest service | serviciul e instalat, la versiunea din arhiva, pornit, cu portul deschis in firewall | il instaleaza sau il actualizeaza. Cand e in regula, butonul devine **Remove** si il scoate |
| Administrator prompts | prompturile de administrator (UAC) apar pe desktopul normal | le muta pe desktopul normal |
| Language bar | bara de limba e ascunsa | o ascunde |
| RDP wrapper | instalat / activ, versiunea `termsrv.dll` | nimic; se schimba din **Use RDP Wrapper** |
| One session per user | se potriveste cu wrapper-ul | il pune pe valoarea recomandata |
| Session time limits | limita RemoteApp nesetata, sesiunile deconectate inchise dupa cel putin 10 minute | 2 ore pentru sesiunile deconectate, fara limita RemoteApp |
| Graphics adapter in remote sessions | politica pentru placa grafica | o porneste |
| Remote Desktop service recovery | Windows reporneste serviciul Remote Desktop daca se opreste neasteptat | 3 reporniri la cate 5 secunde |
| Sleep and hibernation | VM-ul nu intra singur in sleep sau hibernare | "never" in planul de alimentare activ |
| Network adapter power saving | Windows nu opreste placa de retea ca sa economiseasca energie | debifeaza optiunea la placile care o au; se aplica dupa repornirea VM-ului |
| Microsoft Defender and the RDP wrapper | folderul wrapper-ului e exclus din scanare | adauga excluderea |
| Windows version | optional: **Keep version** tine Windows pe versiunea instalata (de exemplu 25H2), ca o versiune noua sa nu inlocuiasca `termsrv.dll`; actualizarile lunare vin in continuare. **Release** scoate setarea | - |

**Apply all** salveaza setarile recomandate ale ferestrei si repara toate randurile cu **Fix**. Wrapper-ul si versiunea de Windows raman cum sunt.

Randurile Network adapter si Microsoft Defender apar dupa cateva secunde, fiindca sunt citite cu PowerShell.

| Setare | Valoare recomandata | De ce |
|---|---|---|
| Allow any program | On | orice program din VM poate fi pornit ca RemoteApp, nu doar cele publicate |
| Allow unlisted programs (policy) | Off | acelasi lucru ca mai sus, prin politica; nu e nevoie de ambele |
| Log off RemoteApp sessions after | Not configured | la test, limita asta a inchis si sesiuni intrerupte cu TIA Portal deschis, cu tot cu lucrul nesalvat |
| End disconnected sessions after | 2 hours | orice sesiune deconectata ramane 2 ore: cea goala, dupa ce inchizi aplicatiile, si cea intrerupta cu aplicatii deschise (conexiune cazuta, host in sleep), ca sa te poti reconecta fara sa pierzi lucrul nesalvat |
| Disconnect idle sessions after | Never | aplicatiile nu se deconecteaza cand nu lucrezi in ele |
| Log off when a time limit is reached | Off | sesiunea se deconecteaza, nu se inchide fortat |
| One session per user | Off cu wrapper, On fara | cu wrapper, consola si aplicatiile au sesiuni separate; fara wrapper, Full desktop preia sesiunea din consola VMware |
| RemoteApp Tray entries | On | fara ea nu merg **File Explorer** si **Close session** din tray-ul de pe host |
| Use RDP Wrapper | On (daca e instalat) | consola si aplicatiile remote au sesiuni separate |
| Show administrator prompts in remote apps | On | prompturile de administrator (UAC) apar pe host; altfel raman invizibile in VM si aplicatia pare blocata |
| Hide the language bar | On | altfel bara de limba a VM-ului apare pe ecranul host-ului si ramane acolo |
| Use the graphics adapter in remote sessions | On | aplicatiile remote deseneaza pe placa grafica a VM-ului (in VMware: Settings > Display > Accelerate 3D graphics); se aplica sesiunilor noi |
| Up to 60 frames per second | dupa preferinta | ridica limita de la 30 la 60 de cadre pe secunda in sesiunile remote; se aplica dupa repornirea VM-ului |

Daca ai salvat Host Options cu o versiune mai veche de 6.6.0.1, la deschidere fereastra arata deja valorile noi la limitele de timp si la One session per user, cu o nota sus; se scriu cand apesi **Save**.

**Save**, apoi inchide si porneste din nou aplicatiile remote ca setarile sa se aplice.

### 1.4 Publicarea aplicatiilor

Ai doua cai. Cea de pe host (2.4) nu cere nimic in VM in afara de prima pornire (1.3): tray-ul citeste programele din Start Menu si face singur intrarile. Cea de mai jos ramane pentru programe care nu au scurtatura in Start Menu sau pentru fisiere `.rdp` cu setari proprii.

1. Butonul **+** (sau **New RemoteApp (advanced)...**) > alegi `.exe`-ul aplicatiei.
2. Selectezi aplicatia in lista > butonul **Create Client Connection...**:
   - **Server address**: IP-ul VM-ului (campul **Alternate server address** il urmeaza singur; il schimbi doar daca VM-ul are si o a doua adresa);
   - **RDP file** (nu MSI installer);
   - **RDP options...**: aici alegi ce trece intre host si VM (Clipboard, Drives `*` pentru drive-urile host-ului etc.) > **Save**. Clipboard, Printers, Serial (COM) ports, Plug and Play devices si Use all monitors se scriu mereu in `.rdp`, cu valoarea din fereastra;
   - **Create...** > salvezi fisierul `.rdp`.
3. Repeti pentru fiecare aplicatie.
4. Copiezi fisierele `.rdp` pe host (folder partajat, stick, drag and drop in VMware).

Setarile din fereastra Create Client Connection (adresa, optiunile RDP) se pastreaza cu butonul **Save**, in `%APPDATA%\RemoteApp Tool\settings.xml`. Fisierul nu depinde de folderul din care rulezi programul sau de versiune, deci raman si dupa ce dezarhivezi o versiune noua. La prima pornire a versiunii 6.5.3.0 sunt preluate setarile versiunii anterioare.

---

## 2. Pe host

### 2.1 Pornire

1. Ruleaza `RemoteApp Tray.exe`. Apare o iconita in tray (zona de langa ceas).
2. Click pe iconita > **Settings...**:
   - **Start with Windows**: On;
   - **Show icon on the taskbar**: On (iconita sta langa ceas, nu sub sageata);
   - **Use the connection settings from the .rdp file**: On. Accepti promptul de administrator. Fara asta, Windows (din aprilie 2026) debifeaza clipboard-ul, drive-urile si restul la fiecare pornire de aplicatie.
3. Adaugi VM-ul si aplicatiile lui din tray (2.4), sau: click pe iconita > **Open apps folder** > copiezi aici fisierele `.rdp` facute in VM.

### 2.2 Parola salvata

1. Click pe iconita > sectiunea VM-ului > **VM settings** > **Save credentials...**
2. Introduci utilizatorul si parola din VM > **Save**.

De acum aplicatiile pornesc fara sa ceara parola.

### 2.3 Folosire zilnica

| Vrei sa... | Faci asa |
|---|---|
| pornesti o aplicatie | click pe iconita din tray > numele aplicatiei |
| deschizi fisierele din VM | click pe iconita > **File Explorer** |
| intri pe desktopul VM-ului | click pe iconita > **Full desktop** (ecran complet). Cu **One session per user** On preia sesiunea din consola VMware; cu wrapper si One session per user Off are sesiunea ei. |
| inchizi sesiunea remote de pe un VM | sectiunea VM-ului > **Close session** |
| vrei text mai clar in aplicatiile remote | e pornit implicit (**Font smoothing**, adica ClearType). La un VM adaugat cu o versiune mai veche: **VM settings** > **RDP options...** > Display > **Font smoothing** On |
| schimbi parola salvata | sectiunea VM-ului > **VM settings** > **Credentials: ... (change...)** |
| adaugi sau scoti aplicatii din meniu | sectiunea VM-ului > **VM settings** > **Refresh apps...** |
| schimbi clipboard, drive-uri, monitoare pentru aplicatiile adaugate din tray | sectiunea VM-ului > **VM settings** > **RDP options...** |

Meniul are cate o sectiune pentru fiecare VM, cu numele lui si **online** / **offline**. Starea vine dintr-o verificare a portului Remote Desktop, facuta la 30 de secunde: **online** inseamna ca portul raspunde, nu ca aplicatiile sunt pornite. La un VM **offline**, tray-ul intreaba inainte sa incerce conectarea.

Sub numele VM-ului pot aparea, citite la 30 de secunde de la serviciul din VM:

- **Needs attention: ...** cand ceva in VM nu e in regula (RemoteApp Tool mai vechi decat tray-ul, setarile neaplicate, Allow any program oprit, limita RemoteApp setata, wrapper oprit); tine mouse-ul pe rand pentru toata lista;
- **Remote session open / disconnected** cand ai o sesiune remote pe acel VM;
- un rand care spune de ce VM-ul nu a putut fi intrebat si ce ai de facut (parola nesalvata, parola neacceptata, serviciul nu raspunde).

### 2.4 VM-uri si aplicatii adaugate din tray

In VM trebuie doar prima pornire din 1.3 (arhiva dezarhivata, RemoteApp Tool pornit o data, schimbarile acceptate).

1. Click pe iconita > **Add VM...** > adresa VM-ului (nume sau IP) si portul Remote Desktop (3389 daca nu l-ai schimbat) > **Add**.
2. La intrebarea **Read the programs of the VM now?** raspunzi **Yes** (sau mai tarziu: **VM settings** > **Refresh apps...**).
3. Daca nu ai parola salvata pentru VM, tray-ul ti-o cere acum: cu ea se conecteaza si la serviciul din VM, si la aplicatii.
4. Apare lista programelor din Start Menu al VM-ului. Bifezi ce vrei in meniu > **Save**.

Pentru fiecare program bifat, tray-ul scrie un fisier `.rdp` si iconita lui in folderul de aplicatii, intr-un subfolder cu numele VM-ului. Programul porneste dupa calea lui din VM, deci nu trebuie publicat in RemoteApp Tool.

Tray-ul vorbeste cu serviciul **RemoteApp Guest** din VM direct prin retea, pe portul 47631, fara conexiune Remote Desktop. Legatura e criptata si serviciul raspunde doar cui se conecteaza cu un utilizator si o parola valabile in VM.

- **Refresh apps...** din nou: citeste lista la zi; ce debifezi dispare din meniu.
- **RDP options...**: optiunile de conectare ale aplicatiilor adaugate din tray, ale lui File Explorer, Full desktop si Close session pentru acel VM. La Save, fisierele `.rdp` facute de tray se rescriu.
- **Remove VM...**: sterge VM-ul din tray si intrarile facute din lista lui. In VM nu se schimba nimic.
- Fisierele `.rdp` puse de tine in folderul de aplicatii raman neatinse si apar in aceeasi sectiune; daca ai acelasi program si de mana, si din lista, apare de doua ori pana stergi unul.
- In lista nu apar aplicatiile din Microsoft Store si scurtaturile care nu duc la un `.exe`; pe acelea le publici din VM (1.4).

---

## 3. Probleme frecvente

| Problema | Rezolvare |
|---|---|
| Tot cere parola | Verifica in tray ca parola e salvata pentru acelasi IP care e in `.rdp`. Daca `.rdp`-ul e facut cu o versiune mai veche de 6.5.3.0, genereaza-l din nou: optiunile vechi implicite cereau parola la fiecare conectare. |
| Clipboard-ul sau drive-urile nu merg | Tray > Settings > **Use the connection settings from the .rdp file** On. Daca in Host Options apare sectiunea **Device redirection policy**, porneste **Remove the redirection policy** > Save. |
| O fereastra a aplicatiei (de exemplu un prompt) nu apare pe host | In VM, Host Options > **Show administrator prompts in remote apps** On. Daca aplicatia ramane blocata: inchide `mstsc.exe` din Task Manager pe host, apoi porneste aplicatia din nou. |
| Bara de limba ramane pe ecran dupa ce inchizi aplicatia | In VM, Host Options > **Hide the language bar** On; apoi inchide `mstsc.exe` din Task Manager pe host o data. |
| Aplicatiile remote se deconecteaza cand intri in consola VMware | E comportamentul fara wrapper; vezi 1.2. |
| La pornirea Windows porneste o versiune veche de RemoteApp Tray | Porneste o data versiunea noua: de la 6.5.3.0, **Start with Windows** se muta singur pe copia pornita ultima. |
| **File Explorer** sau **Close session** din tray nu face nimic sau da eroare | In VM, Host Options > **RemoteApp Tray entries** On > Save (Save trebuie dat o data cu versiunea 6.6.0.2 sau mai noua, ca sa apara intrarea pentru Close session). |
| In meniu scrie **RemoteApp Guest does not answer** sau Refresh apps spune acelasi lucru | In VM porneste RemoteApp Tool (aceeasi versiune ca tray-ul) si accepta schimbarile propuse; asa se instaleaza serviciul si i se deschide portul. Daca VM-ul e in spatele unui NAT cu porturi redirectionate, redirectioneaza si portul 47631. |
| In meniu scrie **The saved user or password is not accepted** | Sectiunea VM-ului > **VM settings** > **Credentials** si salveaza utilizatorul si parola din VM. Dupa un refuz tray-ul nu mai incearca singur, ca sa nu blocheze contul din VM. |
| In meniu scrie **Needs attention: RemoteApp Tool in the VM is older** | Dezarhiveaza in VM versiunea noua peste cea veche, porneste RemoteApp Tool si accepta schimbarile. |
| O aplicatie adaugata din tray nu porneste | In VM porneste RemoteApp Tool si accepta schimbarea **RemoteApp Tray entries** (porneste Allow any program). Daca programul a fost mutat sau dezinstalat in VM: **Refresh apps...** si bifeaza-l din nou. |
| Un VM apare **offline** desi merge | Starea verifica doar portul Remote Desktop al adresei din tray. Verifica adresa si portul (Remove VM si Add VM din nou) si firewall-ul VM-ului; conectarea se poate incerca oricum, raspunzi **Yes** la intrebare. |
| Vreau sa eliberez sesiunea ramasa in VM dupa ce am inchis aplicatiile | Tray > **Close session**. Inchide sesiunea remote de pe acel VM cu tot ce ruleaza in ea; lucrul nesalvat din aplicatiile remote se pierde. Consola VMware nu e afectata. Fara asta, sesiunea se inchide singura dupa limita din Host Options (2 ore). |
