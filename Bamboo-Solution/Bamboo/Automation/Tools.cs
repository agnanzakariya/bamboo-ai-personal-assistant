using System.Collections.Generic;
using System.Linq;

// Bentuk pemanggilan alat yang sama untuk Claude, OpenAI, LM Studio, dan Ollama.
sealed class ToolSpec
{
    public string Name, Description, Schema;
}
sealed class ToolCall
{
    public string Id = "", Name = "", Arguments = "{}";
}
sealed class ToolOutput
{
    public string Id = "", Text = "";
    public bool Failed;
}
sealed class ModelReply
{
    public string Text = "";
    public List<ToolCall> Calls = new List<ToolCall>();
}

static class Tools
{
    const string step = @"{""type"":""object"",""properties"":{
""type"":{""type"":""string"",""enum"":[""http"",""query"",""command"",""ai"",""write"",""open"",""notify""]},
""name"":{""type"":""string"",""description"":""Nama singkat dan unik, dipakai langkah lain untuk mengambil hasilnya""},
""url"":{""type"":""string"",""description"":""http: alamat lengkap""},
""method"":{""type"":""string"",""description"":""http: GET (bawaan), POST, PUT, PATCH, DELETE""},
""headers"":{""type"":""string"",""description"":""http: Nama: nilai, satu per baris""},
""body"":{""type"":""string"",""description"":""http: isi permintaan""},
""connection"":{""type"":""string"",""description"":""query: nama koneksi yang sudah disimpan pengguna""},
""sql"":{""type"":""string"",""description"":""query: satu perintah SQL""},
""command"":{""type"":""string"",""description"":""command: perintah cmd.exe Windows, misalnya git pull atau dotnet test""},
""folder"":{""type"":""string"",""description"":""command: folder kerja, path lengkap""},
""input"":{""type"":""string"",""description"":""command: teks yang dikirim lewat stdin""},
""prompt"":{""type"":""string"",""description"":""ai: tugas untuk AI, biasanya memuat hasil langkah lain""},
""path"":{""type"":""string"",""description"":""write: path file""},
""content"":{""type"":""string"",""description"":""write: isi file""},
""mode"":{""type"":""string"",""enum"":[""replace"",""append""]},
""target"":{""type"":""string"",""description"":""open: nama aplikasi, folder umum, atau situs""},
""message"":{""type"":""string"",""description"":""notify: pesan untuk pengguna""},
""if"":{""type"":""string"",""description"":""Syarat agar langkah dijalankan, misalnya {{cek.ok}} = tidak""},
""expect"":{""type"":""string"",""description"":""Syarat hasil dianggap berhasil, satu per baris, misalnya status = 200 atau rows > 0 atau text berisi ok atau json.data.state = up""},
""on_fail"":{""type"":""string"",""enum"":[""stop"",""continue""],""description"":""Bawaan stop""},
""timeout"":{""type"":""string"",""description"":""Batas waktu dalam detik""},
""rows"":{""type"":""string"",""description"":""query: jumlah baris paling banyak""}},""required"":[""type""]}";
    const string name = @"{""type"":""object"",""properties"":{""name"":{""type"":""string"",""description"":""Nama pipeline""}},""required"":[""name""]}";
    const string none = @"{""type"":""object"",""properties"":{}}";

    public static readonly List<ToolSpec> All = new List<ToolSpec>
    {
        new ToolSpec { Name = "do_step", Description = "Menjalankan satu aksi sekarang juga: http, query, command, write, atau open. Pakai untuk permintaan sekali jalan atau untuk mencoba langkah sebelum menyimpannya sebagai pipeline. Aplikasi menampilkan izin kepada pengguna bila aksinya berisiko.", Schema = step },
        new ToolSpec { Name = "save_pipeline", Description = "Menyimpan pipeline baru, atau mengganti pipeline bernama sama. Pakai saat pengguna ingin sesuatu disimpan, diulang, atau berjalan terjadwal. Pengguna melihat dan menyetujui isinya sebelum disimpan. Setelah disetujui, pipeline berjalan sendiri sesuai jadwal selama Bamboo menyala.\nHasil langkah sebelumnya dipakai dengan {{nama.kolom}}. Kolomnya: ok (ya/tidak), error, text, ms, status (http), json.a.b (jawaban JSON), exit (command), rows, value, dan columns (query). Tersedia juga {{tanggal}} dan {{waktu}}. Hasil langkah tidak boleh dipakai di command, sql, path, folder, atau target. Kirim lewat input.\nRahasia ditulis {{rahasia.nama}} dan hanya boleh di url, headers, body, atau command.\nAgar pipeline tetap lanjut memberi tahu saat pemeriksaan gagal, pakai on_fail continue pada pemeriksaan. Tanpa langkah notify pun, Bamboo sudah memberi tahu saat pipeline gagal atau pulih.", Schema = @"{""type"":""object"",""properties"":{""name"":{""type"":""string""},""about"":{""type"":""string"",""description"":""Kegunaan dalam satu kalimat""},""schedule"":{""type"":""string"",""description"":""Kosong bila manual. Contoh: setiap 5 menit, setiap 2 jam, setiap hari jam 08.00, hari kerja jam 8 dan 17, setiap senin jam 9""},""notify"":{""type"":""string"",""enum"":[""berubah"",""selalu"",""gagal""],""description"":""berubah (bawaan): saat status berganti atau ada pesan notify. selalu: setiap selesai. gagal: hanya saat gagal""},""steps"":{""type"":""array"",""items"":" + step + @"}},""required"":[""name"",""steps""]}" },
        new ToolSpec { Name = "list_pipelines", Description = "Daftar pipeline tersimpan beserta jadwal, langkah, dan hasil terakhirnya.", Schema = none },
        new ToolSpec { Name = "run_pipeline", Description = "Menjalankan pipeline tersimpan sekarang dan mengembalikan hasilnya.", Schema = name },
        new ToolSpec { Name = "manage_pipeline", Description = "Menjeda, mengaktifkan lagi, menghapus, atau melihat riwayat satu pipeline.", Schema = @"{""type"":""object"",""properties"":{""name"":{""type"":""string""},""action"":{""type"":""string"",""enum"":[""pause"",""resume"",""delete"",""history""]}},""required"":[""name"",""action""]}" },
        new ToolSpec { Name = "read_path", Description = "Membaca file teks, atau melihat isi folder, di komputer pengguna.", Schema = @"{""type"":""object"",""properties"":{""path"":{""type"":""string"",""description"":""Path lengkap""}},""required"":[""path""]}" },
        new ToolSpec { Name = "remind", Description = "Memasang pengingat sekali.", Schema = @"{""type"":""object"",""properties"":{""text"":{""type"":""string"",""description"":""Waktu lalu isinya, misalnya: 10 menit lagi minum air, atau: besok jam 7 pagi olahraga""}},""required"":[""text""]}" },
        new ToolSpec { Name = "computer_status", Description = "Baterai, RAM, dan sisa penyimpanan komputer.", Schema = none }
    };
}
