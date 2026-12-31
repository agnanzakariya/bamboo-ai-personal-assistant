# Bamboo

![Panda Bamboo melambai](docs/img/preview.png)

Asisten digital berbentuk panda yang duduk di desktop Windows. Bamboo mengingatkan, membuka aplikasi, dan bisa diajak ngobrol.

**[Lihat halaman Bamboo](https://agnanzakariya.github.io/bamboo-ai-personal-assistant/)**

- **Perintah lokal:** "ingatkan 10 menit lagi untuk minum", "buka notepad", "cari resep soto di google", "cek komputer".
- **Agent dan pipeline:** minta "cek API ini setiap 5 menit", query terjadwal, atau build proyek. Bamboo menyusunnya, meminta persetujuan, lalu menyimpan dan menjalankannya.
- **Panda yang hidup:** matanya mengikuti kursor, menyamping saat diklik, dan ekspresinya ikut suasana obrolan.
- **AI pilihanmu:** LM Studio, Ollama, OpenAI, atau Claude. Tanpa AI, perintah lokal tetap berjalan.
- **Pembaruan mudah:** Bamboo memberi tahu saat ada versi baru. Cukup klik Update di Bamboo Info.
- **Memori opsional:** catatan Markdown yang bisa dibuka di Obsidian. Mati sejak awal.

## Memasang

[Unduh Bamboo untuk Windows](https://github.com/agnanzakariya/bamboo-ai-personal-assistant/releases/latest/download/Bamboo-Setup.exe), lalu jalankan `Bamboo-Setup.exe`. Bamboo dipasang untuk akun Windows-mu tanpa hak administrator, dan sejak awal menyala setiap kali Windows dimulai. Pilihan itu bisa dimatikan saat memasang atau lewat klik kanan panda.

Bamboo belum punya tanda tangan digital, jadi Windows mungkin menampilkan peringatan saat pertama dijalankan. Kode SHA-256 ada di [halaman rilis](https://github.com/agnanzakariya/bamboo-ai-personal-assistant/releases/latest).

Kalau versi 5.0 sedang berjalan, klik kanan pandanya dan pilih Keluar sebelum memasang.

## Menjalankan dari kode

Perlu Windows 10 atau 11 dan Visual Studio dengan workload .NET desktop development serta .NET Framework 4.8 Targeting Pack.

```powershell
git clone https://github.com/agnanzakariya/bamboo-ai-personal-assistant.git
```

Buka `Bamboo-Solution/Bamboo.sln`, lalu tekan F5. Detail build, uji, dan susunan kode ada di [README solution](Bamboo-Solution/README.md). Cara pemakaian ada di [Panduan.txt](Bamboo-Solution/Panduan.txt).

## Isi repo

| Folder | Isi |
| --- | --- |
| Bamboo-Solution | Kode aplikasi C# |
| docs | Halaman web di github.io |
| Bamboo_Chat_Assets.zip | Aset desain asli |

## Lisensi

[MIT](LICENSE)
