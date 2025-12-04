namespace KuyumSmart.RateAgent.Data;

public class RateData
{
    public int Id { get; set; }
    public string Kaynak { get; set; } = string.Empty; // Harem, Altın Kaynak vb.
    public DateTime Sorgulama { get; set; } // Verinin alındığı zaman
    
    // Altın bilgileri
    public decimal? Altin { get; set; }
    public DateTime? AltinTarihi { get; set; }
    
    // Gümüş bilgileri
    public decimal? Gumus { get; set; }
    public DateTime? GumusTarihi { get; set; }
    
    public DateTime ReceivedAt { get; set; } // Veritabanına kaydedilme zamanı
    public string? RawMessage { get; set; } // Orijinal JSON mesajı (opsiyonel)
}

