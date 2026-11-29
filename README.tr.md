<p align="center">
  <img src="src/DisplayPilot.App/Assets/DisplayPilot-logo.png" alt="DisplayPilot logosu" width="220">
</p>

<h1 align="center">DisplayPilot</h1>

<p align="center">
  Windows 11'de çoklu ekran, konsol (TV) ve özel ekran düzenleri arasında güvenle geçiş.<br>
  Türkçe · <a href="README.md">English</a>
</p>

DisplayPilot, birden çok monitör ve bir TV süren bilgisayarlar için küçük bir WPF uygulamasıdır. Ekranlarınızı bir kez eşleştirip adlandırırsınız; sonra tek tıkla **Çoklu Ekran**, **Konsol** (yalnız TV) ve kendi **özel düzenleriniz** arasında geçersiniz. Her geçiş önce doğrulanır, sonra kontrol edilir ve bir sorun çıkarsa kendiliğinden geri alınır.

![Genel bakış](docs/images/overview-dark.png)

## İndirme

En son sürümü [**Releases** sayfasından](https://github.com/malpsaridayi/DisplayPilot/releases/latest) indirin:

- `DisplayPilot-<sürüm>-setup.exe` – kurulum sihirbazı (önerilir). Yönetici izni gerekmez; kullanıcıya özel kurulur, Başlat menüsü girdisi ve kaldırıcı ekler.
- `DisplayPilot-<sürüm>-portable.zip` – kurulum gerektirmez; çıkarıp çalıştırın (.NET çalışma zamanı içindedir).

Uygulama kod imzalı olmadığından Windows SmartScreen ilk çalıştırmada uyarı verebilir ("Ek bilgi" → "Yine de çalıştır").

## Özellikler

- **Ekran eşleştirme** – her ekranı tanıyın, ad ve rol (Monitör veya Konsol/TV) verin. Aynı model monitörler; model adına, sıraya veya `\\.\DISPLAYx` adına değil, kayıtlı kimliğe göre ayrılır.
- **Düzenler** – Çoklu Ekran, Konsol, monitörlerinizin herhangi bir alt kümesi ve mevcut düzenden kaydettiğiniz adlı özel düzenler. Özel profiller yeniden adlandırılabilir veya silinebilir.
- **Güvenli geçiş** – ön doğrulama (`SDC_VALIDATE`), çalışan düzenin anlık görüntüsü, uygulama sonrası doğrulama ve bağımsız kurtarma süreci (`DisplayPilot.Recovery.exe`). Genel kurtarma kısayolu (varsayılan `Ctrl+Alt+Shift+F12`) geçişten önceki düzeni geri yükler.
- **Açılış düzeni** – başarıyla doğrulanan her seçim Windows açılış düzenine kaydedilir; normal Yeniden Başlat son seçilen modu oturum açma ekranında gösterir. İsteğe bağlı tepsi eylemi PC'yi kapatmadan önce üç monitör düzenini kaydeder; sonraki fiziksel açılış monitörlerde olur. Windows'un normal Kapat komutu bu ayrımı sağlamaz.
- **Ses** – Konsol'a geçince TV'nin ses çıkışı seçilir; geri dönünce önceki çıkış geri gelir.
- **Tepsi menüsü** – o anki düzeni gösteren ve tek tıkla geçiş sağlayan temalı açılır kart.
- **Görünüm** – açık, koyu veya Windows'u izleyen tema, altı vurgu paleti ve beş dil (Türkçe, English, Deutsch, Français, Español); hepsi çalışırken değiştirilebilir.
- **Telefondan kontrol (isteğe bağlı)** – aynı ağdaki telefonunuzdan düzen değiştirin; varsayılan olarak kapalı, yalnızca yerel ağ, QR ile eşleşme ve bilgisayarda onay.
- **Uygulama içi güncelleme** – sürüm numarasına tıklayınca GitHub'da yeni sürüm denetlenir; kurulum dosyası çalıştırılmadan önce (SHA-256) doğrulanır.
- **Gizlilik** – siz istemedikçe ağa çıkılmaz: isteğe bağlı uzaktan kontrol ve sürüme tıklayınca yapılan güncelleme denetimi. Hatalar, uyarılar ve geri almalar yalnızca bu bilgisayara kaydedilir; 30 günden eskiler silinir.

<table>
  <tr>
    <td><img src="docs/images/profiles-dark.png" alt="Monitörler ve profiller"></td>
    <td><img src="docs/images/settings-light.png" alt="Açık temada ayarlar"></td>
  </tr>
  <tr>
    <td align="center">Monitör seçimi, özel profiller, ses</td>
    <td align="center">Ayarlar: tema, palet, kurtarma</td>
  </tr>
  <tr>
    <td><img src="docs/images/startup-layout-dialog.png" alt="Açılış düzeni onayı"></td>
    <td align="center"><img src="docs/images/tray-menu.png" alt="Tepsi menüsü"></td>
  </tr>
  <tr>
    <td align="center">Açılış düzenine dokunmadan önce açık onay</td>
    <td align="center">Tepsi menüsü</td>
  </tr>
</table>

Ekran görüntülerindeki cihaz model adları bulanıklaştırılmıştır. Arayüz İngilizce gösterilmiştir.

## Telefondan kontrol

*Ayarlar ve Kurtarma* bölümünde **Uzaktan kontrol**'ü açın, telefonunuzun kamerasıyla QR kodu okutun ve telefonu bilgisayarda onaylayın. Mobil sayfa uygulamanın tema ve paletini yansıtır; telefon kendi dilini seçebilir.

<p align="center"><img src="docs/images/phone-overview.jpg" alt="Mobil sayfa" width="280"></p>

- Varsayılan olarak kapalıdır. Yalnızca yerel ağda (özel adresler) HTTPS ile sunulur; internete hiçbir şey açılmaz.
- Eşleşme için tek kullanımlık kod (3 dakika geçerli) **ve** bilgisayarda onayınız gerekir. Her telefonun kendi anahtarı vardır ve istediğiniz zaman kaldırılabilir.
- Telefon düzen değiştirebilir ve kurtarma isteyebilir; sonraki açılış davranışı seçilen politikaya bağlıdır. Telefon profil silemez veya adlandıramaz, ekran eşleştiremez.
- Sayfa ilk dokunuşta tam ekrana geçer (üstteki düğmeyle açılıp kapanır). Bu bilgisayarda üretilen küçük bir yerel kök sertifikanın imzaladığı sertifikayı kullanır; tarayıcı bir kez kabul etmenizi ister. Adres çubuğu olmayan gerçek bir uygulama olarak yüklemek için sayfanın altındaki bağlantıdan yerel kök sertifikayı indirip Android'de **CA sertifikası** olarak kurun, sonra tarayıcı menüsünden **Uygulamayı yükle**'yi seçin. Kök yalnızca özel ağ adresleriyle sınırlıdır (name constraints) ve özel anahtarı bilgisayardan çıkmaz.
- Windows Güvenlik Duvarı ilk seferde izin isteyebilir; özel ağlara izin verin.

## Güncelleme

Sol alttaki sürüm numarasına tıklayın. DisplayPilot GitHub'da yeni sürüm arar, sorar, kurulum dosyasını indirir, sürümle birlikte yayınlanan SHA-256 değeriyle doğrular, sessizce kurar ve yeniden açılır. Profilleriniz ve ayarlarınız korunur. Yalnızca siz tıkladığınızda GitHub'a bağlanır.

## Gereksinimler

- Windows 11, x64
- Derlemek için: .NET 10 SDK

## Derleme ve test

```powershell
dotnet build DisplayPilot.sln -c Release
dotnet test tests\DisplayPilot.Core.Tests
dotnet test tests\DisplayPilot.App.Tests
dotnet test tests\DisplayPilot.Integrations.Tests
```

`tests\DisplayPilot.Windows.Tests` gerçek ekran donanımınızla konuşur (yalnızca okuma ve doğrulama). Bilinçli çalıştırın; çözümün tamamı için `dotnet test` bunu da içerir.

Sürüm paketlerini (taşınabilir ve framework bağımlı) oluşturmak için `packaging\Build-Release.ps1 -DotnetPath <dotnet.exe yolu>` kullanın; kurulum sihirbazı `packaging\DisplayPilot.iss` dosyasından [Inno Setup 6](https://jrsoftware.org/isinfo.php) ile derlenir. Kurulum, kurtarma ve günlük notları [`packaging/KULLANIM.md`](packaging/KULLANIM.md) içindedir.

`DisplayPilot.App.exe` ve `DisplayPilot.Recovery.exe` aynı klasörde kalmalıdır.

## Proje yapısı

| Klasör | İçerik |
|---|---|
| `src/DisplayPilot.Core` | Modeller, kimlik eşleme, profil deposu, yerelleştirme |
| `src/DisplayPilot.Windows` | Windows ekran yapılandırması (CCD) arayüzü, geçiş ve geri alma |
| `src/DisplayPilot.Integrations` | Ses uç noktaları |
| `src/DisplayPilot.Remote` | İsteğe bağlı telefondan kontrol: HTTPS sunucusu, eşleşme, mobil web sayfası |
| `src/DisplayPilot.App` | WPF arayüzü |
| `src/DisplayPilot.Recovery` | Bağımsız kurtarma aracı |
| `tests/` | Birim testleri |

## Veri ve gizlilik

Profiller, ayarlar, eşleşmiş telefonların anahtarları (özet olarak) ve günlükler `%LOCALAPPDATA%\DisplayPilot` altında tutulur. Hiçbir şey yüklenmez; dışarı giden tek istek, sizin başlattığınız güncelleme denetimidir. Profiller ekranlarınızın cihaz yollarını içerir ve bu depoya girmez.

## Durum ve sınırlamalar

- Birim testleri ve donanım testleri (`DisplayPilot.Windows.Tests`, yalnızca okuma ve doğrulama) geliştiricinin kendi kurulumunda (birkaç monitör ve HDMI bağlı bir TV) geçmektedir; bilinen açık bir sorun yoktur. Diğer donanımlar denenmemiştir.
- TV'nin güç veya giriş değişikliğine tepki verip vermediği algılanamaz; DisplayPilot yalnızca Windows'un ekran yapılandırmasını yönetir.
- Çeviriler makine desteğiyle yazılmıştır; ana dili konuşanlarca gözden geçirilmelidir.
- Kullanım sorumluluğu size aittir: ekran düzenini değiştirmek ekranların kararmasına yol açabilir. Denemeden önce kurtarma kısayolunu öğrenin.

## Lisans

[MIT](LICENSE) © 2026 ALP SARIDAYI
