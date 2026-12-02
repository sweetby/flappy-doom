# Flappy Doom: Battleworld Fethi

Game Jam için C# ile yazılmış, Flappy Bird tarzında bir oyun. Doctor Doom olarak Battleworld'ün sütunları arasından uçuyorsun; Arkan enerjisi ve Infinity Gauntlet gücünü kullanarak ilerliyorsun.

## Özellikler

- Windows Forms ile yazılmış, kod dışında hiçbir oyun motoru kullanılmayan 2D oyun
- Arkan Enerji Patlaması: enerjinin %35'ini harcayan atış
- Infinity Gauntlet ultisi: 20 puan karşılığında önündeki 5 sütunu toza çeviriyor. Puanın yetmezse eldiven 2,5 saniye kırmızı titriyor.
- Kendi ses motoru (`SoundEngine.cs`)

## Kontroller

| Tuş | İşlev |
| --- | --- |
| Boşluk / W / Yukarı ok / Sol tık | Uç |
| F / E / Sağ tık / Alttaki düğme | Arkan Enerji Patlaması |
| G / Sağ üstteki Gauntlet dairesi | Infinity Gauntlet ultisi |
| Enter | Oyunu başlat / yeniden başlat |

## Çalıştırma (Windows)

**Kurulum gerektirmeyen yöntem:** `OYNA.bat` dosyasına çift tıkla. Windows'ta hazır bulunan C# derleyicisi (`csc.exe`) oyunu birkaç saniyede `FlappyDoom.exe` olarak derler ve başlatır. Sonraki açılışlarda doğrudan `FlappyDoom.exe` dosyasını da çalıştırabilirsin.

**Visual Studio veya .NET SDK ile:** `FlappyDoom.sln` dosyasını Visual Studio'da açıp F5'e bas. Ya da terminalde şunu çalıştır:

```
dotnet run --project FlappyDoom.csproj -c Release
```

Tek dosyalık bir EXE almak için:

```
dotnet publish -c Release -r win-x64 --self-contained
```

## Teknolojiler

- C#
- .NET 8 / .NET Framework 4
- Windows Forms (GDI+ ile çizim)

## Dosyalar

| Dosya | İçerik |
| --- | --- |
| `Program.cs` | Giriş noktası |
| `GameForm.cs` | Oyun döngüsü, çizim, kontroller |
| `SoundEngine.cs` | Ses efektleri |
| `OYNA.bat` | Tek tıkla derleyip çalıştırma |
