# Ghid de instalare - RemoteApp Tool si RemoteApp Tray

Arhiva de release contine doua programe:

| Program | Unde ruleaza | La ce foloseste |
|---|---|---|
| `RemoteApp Tool.exe` | in VM (guest) | publica aplicatiile ca RemoteApp, genereaza fisierele .rdp, setarile VM-ului (Host Options) |
| `RemoteApp Tray.exe` | pe host | lanseaza aplicatiile din tray, parola salvata per VM, setarile Remote Desktop ale host-ului |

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

### 1.3 Host Options (RemoteApp Tool > Tools > Host Options...)

La prima deschidere pe un VM, setarile de mai jos sunt deja selectate; apesi doar **Save**. Butonul **Recommended** le readuce oricand.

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
3. Click pe iconita > **Open apps folder** > copiezi aici fisierele `.rdp` din VM.

### 2.2 Parola salvata

1. Click pe iconita > **Credentials** > numele VM-ului (`save...`)
2. Introduci utilizatorul si parola din VM > **Save**.

De acum aplicatiile pornesc fara sa ceara parola.

### 2.3 Folosire zilnica

| Vrei sa... | Faci asa |
|---|---|
| pornesti o aplicatie | click pe iconita din tray > numele aplicatiei |
| deschizi fisierele din VM | click pe iconita > **File Explorer** |
| intri pe desktopul VM-ului | click pe iconita > **Full desktop** (ecran complet). Cu **One session per user** On preia sesiunea din consola VMware; cu wrapper si One session per user Off are sesiunea ei. |
| schimbi parola salvata | Credentials > numele VM-ului (`change...`) |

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
| Vreau sa eliberez sesiunea ramasa in VM dupa ce am inchis aplicatiile | Tray > **Close session**. Inchide sesiunea remote de pe acel VM cu tot ce ruleaza in ea; lucrul nesalvat din aplicatiile remote se pierde. Consola VMware nu e afectata. Fara asta, sesiunea se inchide singura dupa limita din Host Options (2 ore). |
