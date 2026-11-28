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
- **Açılış düzeni** – Windows'un açılışta kullandığı düzen yalnızca siz açıkça kaydettiğinizde değişir.
- **Ses** – Konsol'a geçince TV'nin ses çıkışı seçilir; geri dönünce önceki çıkış geri gelir.
- **Tepsi menüsü** – o anki düzeni gösteren ve tek tıkla geçiş sağlayan temalı açılır kart.
- **Görünüm** – açık, koyu veya Windows'u izleyen tema, altı vurgu paleti ve beş dil (Türkçe, English, Deutsch, Français, Español); hepsi çalışırken değiştirilebilir.
- **Gizlilik** – ağ erişimi yoktur. Hatalar, uyarılar ve geri almalar yalnızca bu bilgisayara kaydedilir; 30 günden eskiler silinir.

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
| `src/DisplayPilot.App` | WPF arayüzü |
| `src/DisplayPilot.Recovery` | Bağımsız kurtarma aracı |
| `tests/` | Birim testleri |

## Veri ve gizlilik

Profiller, ayarlar ve günlükler `%LOCALAPPDATA%\DisplayPilot` altında tutulur. Hiçbir şey yüklenmez. Profiller ekranlarınızın cihaz yollarını içerir ve bu depoya girmez.

## Durum ve sınırlamalar

- Birim testleri ve donanım testleri (`DisplayPilot.Windows.Tests`, yalnızca okuma ve doğrulama) geliştiricinin kendi kurulumunda (birkaç monitör ve HDMI bağlı bir TV) geçmektedir; bilinen açık bir sorun yoktur. Diğer donanımlar denenmemiştir.
- TV'nin güç veya giriş değişikliğine tepki verip vermediği algılanamaz; DisplayPilot yalnızca Windows'un ekran yapılandırmasını yönetir.
- Çeviriler makine desteğiyle yazılmıştır; ana dili konuşanlarca gözden geçirilmelidir.
- Kullanım sorumluluğu size aittir: ekran düzenini değiştirmek ekranların kararmasına yol açabilir. Denemeden önce kurtarma kısayolunu öğrenin.

## Lisans

[MIT](LICENSE) © 2026 ALP SARIDAYI