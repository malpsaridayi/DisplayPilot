# DisplayPilot

Windows 11 için çoklu ekran düzeni yöneticisi / A multi-display layout manager for Windows 11.

Bilgisayarınızdaki ekranları bir kez eşleştirip adlandırırsınız; sonra tek tıkla **Çoklu Ekran**, **Konsol** (TV) ve kendi kaydettiğiniz **özel düzenler** arasında güvenle geçersiniz. Her geçiş doğrulanır, başarısız olursa önceki düzene otomatik dönülür.

## Özellikler
- Ekran eşleştirme: ekranları tanıyın, adlandırın, rol verin (Monitör / Konsol-TV). Aynı model ekranlar kayıtlı kimlikle ayrılır.
- Çoklu Ekran, Konsol ve özel düzenler; monitör alt kümesi seçimi.
- Güvenli geçiş: ön doğrulama, anlık görüntü, bağımsız geri alma süreci (`DisplayPilot.Recovery.exe`), kurtarma kısayolu.
- Windows açılış düzenini yalnızca siz kaydedersiniz.
- Konsol geçişinde TV ses çıkışı seçimi ve geri dönüşte eski çıkışın geri yüklenmesi.
- Sistem tepsisi menüsü, tanıma katmanı, otomatik yerel hata kaydı (ağa gönderim yok).
- Beş dil (Türkçe, English, Deutsch, Français, Español), açık / koyu / sistem teması ve altı renk paleti.

## Gereksinimler
Windows 11 x64. Derlemek için .NET 10 SDK.

## Derleme ve test
```powershell
dotnet build DisplayPilot.sln -c Release
dotnet test tests\DisplayPilot.Core.Tests
dotnet test tests\DisplayPilot.App.Tests
dotnet test tests\DisplayPilot.Integrations.Tests
```
Paket oluşturmak için `packaging\Build-Release.ps1`; kullanım ve kurulum notları `packaging\KULLANIM.md` içindedir. `tests\DisplayPilot.Windows.Tests` gerçek ekran donanımıyla konuşur (yalnızca okuma/doğrulama); bilinçli olarak çalıştırın.

## Yapı
| Klasör | İçerik |
|---|---|
| `src/DisplayPilot.Core` | Modeller, kimlik eşleme, profil deposu, yerelleştirme |
| `src/DisplayPilot.Windows` | CCD (SetDisplayConfig) arayüzü, geçiş ve geri alma |
| `src/DisplayPilot.Integrations` | Ses uç noktaları |
| `src/DisplayPilot.App` | WPF arayüzü |
| `src/DisplayPilot.Recovery` | Bağımsız kurtarma aracı |
| `tests/` | Birim testleri |

## Durum ve uyarılar
- Gerçek donanım davranışı yalnızca geliştiricinin kendi kurulumunda denenmiştir; diğer donanımlarda test edilmemiştir.
- Çeviriler makine destekli yazılmıştır; ana dili konuşanlarca gözden geçirilmelidir.
- Lisans: MIT (bkz. `LICENSE`).
- Kişisel veriler (`profiles.json`, günlükler) `%LOCALAPPDATA%\DisplayPilot` altında tutulur ve depoya girmez.