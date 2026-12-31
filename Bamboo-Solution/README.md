# Bamboo 5.3

Asisten digital berbentuk panda yang tinggal di desktop Windows. Satu project C# untuk .NET Framework 4.8. Panda memakai Windows Forms, sedangkan jendela chat, balon dan dialog memakai WPF. Seluruh antarmuka dibuat lewat kode. Tidak ada berkas Designer. Satu-satunya paket NuGet adalah Anthropic, SDK resmi untuk Claude. Visual Studio memulihkannya otomatis saat build.

## Menjalankan di Visual Studio

1. Siapkan Visual Studio dengan workload .NET desktop development dan .NET Framework 4.8 Targeting Pack.
2. Ekstrak seluruh ZIP ke folder yang dapat ditulis. Buka Bamboo.sln.
3. Pilih Debug dan Any CPU. Tekan F5. Panda muncul di pojok kanan bawah desktop.
4. Klik panda atau tekan Ctrl+Alt+B untuk membuka obrolan. Klik kanan lalu pilih Keluar untuk menghentikan aplikasi.
5. Lihat Panduan.txt untuk mode demo, AI lokal, API, suara dan memori Obsidian.

Pengaturan ada di %LOCALAPPDATA%\Bamboo4, sama dengan versi 4.0, jadi memori lama tetap terbaca. Untuk pengujian terisolasi gunakan opsi --test.

## Build dari Developer PowerShell for Visual Studio

Jalankan dari folder solution.

```powershell
msbuild Bamboo.sln /restore /t:Rebuild /p:Configuration=Debug
msbuild Bamboo.sln /restore /t:Rebuild /p:Configuration=Release
```

Output berada di Bamboo/bin/Debug atau Bamboo/bin/Release. Untuk membagikan aplikasi, buat installernya.

## Membuat installer

Perlu Inno Setup 6. Dari folder solution:

```powershell
.\Installer\build.ps1
```

Hasilnya Installer/Output/Bamboo-Setup.exe. Installer memasang Bamboo untuk pengguna aktif tanpa hak administrator, membuat pintasan di menu Start, dan menyalakan Bamboo saat Windows mulai. Opsi `/VERYSILENT` memasang tanpa jendela.

## Merilis versi baru

1. Ubah nomor di Bamboo/Properties/AssemblyInfo.cs dan tambahkan catatannya di urutan teratas Bamboo/riwayat.json.
2. Jalankan `build.ps1`. Selain installer, skrip ini membuat Installer/Output/versi.json yang berisi ukuran dan SHA-256.
3. Terbitkan rilis GitHub dengan tag `v` diikuti nomor versi, misalnya `v5.3`, dan lampirkan Bamboo-Setup.exe.
4. Setelah rilisnya bisa diunduh, salin versi.json ke docs/versi.json lalu push. Bamboo yang sedang menyala mengabarkan versi itu ke pengguna.

## Uji mandiri

```powershell
Set-Location .\Bamboo\bin\Release
.\Bamboo.exe --test | Out-Null
.\Bamboo.exe --test | Out-Null
Get-Content .\test.txt
```

Jalankan dua kali di folder yang sama untuk memeriksa persistensi. Uji membuka jendela sementara, memakai vault isolated-test, dan menulis test.txt. Periksa hasil PASS, mock dan pesan kesalahan. Chat serta transkripsi API memakai simulasi. Uji suara Windows bergantung pada komponen yang terpasang.

## Lokasi kode

| Folder | Isi |
| --- | --- |
| Desktop | Pet.cs berisi Main, loop render dan input mouse. UI.cs menghubungkan panda dengan chat dan menyimpan pilihan. ChatWindow.cs berisi jendela chat, balon dan dialog. Assets.cs membaca SVG dan emoji berwarna. |
| Assistant | Actions.cs berisi perintah Windows: pengingat, buka aplikasi, pencarian dan status komputer. |
| Automation | Pipeline.cs berisi format pipeline, jadwal dan brankas rahasia. Runner.cs menjalankan langkah. Tools.cs mendaftar alat untuk AI. Agent.cs mengatur percakapan dengan alat, izin dan penjadwal. Panels.cs berisi jendela Pipeline. |
| Updates | Release.cs membaca daftar versi serta mengunduh dan memeriksa installer. Info.cs berisi jendela Bamboo Info dan pemeriksaan berkala. |
| Assets | SVG dan karakter dari Bamboo_Chat_Assets.zip, tertanam di dalam EXE. Lapisan lain di folder character dibuat dari bamboo-wave.png. |
| Animation | Art.cs menggerakkan potongan karakter dan menggambar ekspresi. |
| Conversation | AI.cs mengelola penyedia AI dan suara. Claude.cs berbicara dengan Claude API. Recorder.cs menangani mikrofon. |
| Memory | Memory.cs membaca dan menulis Markdown. Behavior.cs mengatur interaksi dan kebiasaan. |
| Diagnostics | Test.cs memuat pengujian bawaan. AgentTest.cs menguji agent dan pipeline. UpdateTest.cs menguji pembaruan. |
| Properties | AssemblyInfo.cs menyimpan metadata versi. |

Jangan menyimpan API key di source code. Gunakan dialog Atur AI atau variabel lingkungan OPENAI_API_KEY dan ANTHROPIC_API_KEY. Untuk Claude, `ant auth login` juga bisa dipakai, lihat https://platform.claude.com/docs/en/cli-sdks-libraries/cli/quickstart.
