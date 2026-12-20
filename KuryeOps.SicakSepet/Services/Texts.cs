namespace KuryeOps.SicakSepet.Services;

/// <summary>
/// Sitenin metinleri (TR ve EN). Dil "ss-dil" çerezinden; /dil/en ve /dil/tr değiştirir. Her anahtar iki dilde de vardır (test sınar).
/// Kurallar: kısa ve somut cümle, ünlem ve uzun tire yok; hata ne olduğunu ve ne yapılacağını söyler, özür dilemez.
/// </summary>
public static class Texts
{
    public const string Cookie = "ss-dil";

    public static readonly IReadOnlyDictionary<string, (string Tr, string En)> All = new Dictionary<string, (string, string)>
    {
        ["brand"] = ("Sıcak Sepet", "Sıcak Sepet"),
        ["tagline"] = ("Mahallenin yemeği kapına gelsin", "Food from your neighbourhood, at your door"),
        ["nav.restaurants"] = ("Restoranlar", "Restaurants"),
        ["nav.orders"] = ("Siparişlerim", "My orders"),
        ["nav.cart"] = ("Sepet", "Basket"),
        ["nav.logout"] = ("Çıkış", "Sign out"),
        ["nav.lang"] = ("English", "Türkçe"),
        ["nav.skip"] = ("İçeriğe geç", "Skip to content"),
        ["track.label"] = ("Sipariş takip", "Track an order"),
        ["track.placeholder"] = ("YM-70004", "YM-70004"),
        ["track.go"] = ("Bul", "Find"),
        ["login.title"] = ("Giriş yap", "Sign in"),
        ["login.lead"] = ("Demo hesaplarından biriyle girin. Yeni üyelik yok.", "Sign in with one of the demo accounts. There is no sign-up."),
        ["login.email"] = ("E-posta", "Email"),
        ["login.password"] = ("Şifre", "Password"),
        ["login.submit"] = ("Giriş yap", "Sign in"),
        ["login.bad"] = ("E-posta ya da şifre hatalı. Bilgileri kontrol edip tekrar deneyin.", "The email or password is wrong. Check them and try again."),
        ["login.not_ready"] = ("Site henüz Transvia'ya bağlanmadı. Transvia klasöründe provision-sicak-sepet komutunu çalıştırın.", "The site is not connected to Transvia yet. Run the provision-sicak-sepet command in the Transvia folder."),
        ["address.line"] = ("Teslimat adresi: {0}, {1}", "Delivery address: {0}, {1}"),
        ["address.change"] = ("Adresi değiştir", "Change address"),
        ["address.title"] = ("Teslimat adresi", "Delivery address"),
        ["address.lead"] = ("Mahallenizi seçin. Restoranlar ve kurye bu yakaya göre gelir.", "Choose your neighbourhood. Restaurants and couriers follow this side of the city."),
        ["address.hood"] = ("Mahalle", "Neighbourhood"),
        ["address.street"] = ("Açık adres", "Street address"),
        ["address.street_hint"] = ("Sokak, bina ve daire numarası", "Street, building and flat number"),
        ["address.save"] = ("Adresi kaydet", "Save address"),
        ["address.saved"] = ("Adres kaydedildi.", "Address saved."),
        ["address.street_cleared"] = ("Mahalle değişti. Bu mahalledeki açık adresi yazın.", "The neighbourhood changed. Enter the street address in this neighbourhood."),
        ["address.street_stale"] = ("Mahalle değişti ama açık adres eskisiyle aynı. Yeni mahalledeki açık adresi yazıp kaydedin.", "The neighbourhood changed but the street address is the old one. Enter the street address in the new neighbourhood and save."),
        ["address.street_required"] = ("Açık adres boş. Adresi yazıp kaydedin, sonra siparişi verin.", "The street address is empty. Enter and save it, then place the order."),
        ["address.side_changed"] = ("Yaka değişti. Sepetiniz boşaltıldı; bu yakadaki restoranlardan seçin.", "The side of the city changed. Your basket was emptied; choose from restaurants on this side."),
        ["address.bad"] = ("Adres eksik. Mahalle seçin ve açık adresi girin.", "The address is incomplete. Choose a neighbourhood and enter the street address."),
        ["side.Anadolu"] = ("Anadolu yakası", "Asian side"),
        ["side.Avrupa"] = ("Avrupa yakası", "European side"),
        ["list.title"] = ("{0} restoranları", "Restaurants on the {0}"),
        ["cuisine.balik"] = ("Balık", "Fish"),
        ["cuisine.burger"] = ("Burger", "Burgers"),
        ["cuisine.cigkofte"] = ("Çiğ köfte", "Çiğ köfte"),
        ["cuisine.corba"] = ("Çorba", "Soup"),
        ["cuisine.doner"] = ("Döner", "Döner"),
        ["cuisine.ev"] = ("Ev yemekleri", "Home cooking"),
        ["cuisine.kahvalti"] = ("Kahvaltı", "Breakfast"),
        ["cuisine.kebap"] = ("Kebap", "Kebab"),
        ["cuisine.pide"] = ("Pide", "Pide"),
        ["cuisine.pizza"] = ("Pizza", "Pizza"),
        ["cuisine.sushi"] = ("Sushi", "Sushi"),
        ["cuisine.tantuni"] = ("Tantuni", "Tantuni"),
        ["cuisine.tatli"] = ("Tatlı", "Desserts"),
        ["cuisine.vegan"] = ("Vegan", "Vegan"),
        ["list.prep"] = ("Hazırlık {0} dk", "Ready in {0} min"),
        ["list.min"] = ("En az sepet {0}", "Minimum basket {0}"),
        ["list.empty"] = ("Bu yakada açık restoran yok.", "No restaurants are open on this side."),
        ["menu.add"] = ("Sepete ekle", "Add to basket"),
        ["menu.qty"] = ("Adet", "Quantity"),
        ["menu.added"] = ("{0} sepete eklendi.", "{0} added to the basket."),
        ["menu.switched"] = ("Sepette başka restoranın ürünleri vardı; sepet bu restoran için yeniden başladı.", "The basket held items from another restaurant; it now starts over for this restaurant."),
        ["menu.back"] = ("Restoranlara dön", "Back to restaurants"),
        ["cart.title"] = ("Sepet", "Basket"),
        ["cart.empty"] = ("Sepet boş. Bir restorandan ürün ekleyin.", "The basket is empty. Add items from a restaurant."),
        ["cart.total"] = ("Toplam", "Total"),
        ["cart.remove"] = ("Çıkar", "Remove"),
        ["cart.update"] = ("Güncelle", "Update"),
        ["cart.below_min"] = ("Sepet tutarı bu restoranın en az sepetinin ({0}) altında. {1} daha ekleyin.", "The basket is below this restaurant's minimum ({0}). Add {1} more."),
        ["cart.payment"] = ("Ödeme kapıda yapılır. Bu bir demo sitesidir.", "Payment is made at the door. This is a demo site."),
        ["cart.place"] = ("Siparişi ver", "Place the order"),
        ["cart.deliver_to"] = ("Teslimat: {0}", "Deliver to: {0}"),
        ["order.title"] = ("Sipariş {0}", "Order {0}"),
        ["order.restaurant"] = ("Restoran", "Restaurant"),
        ["order.address"] = ("Teslimat adresi", "Delivery address"),
        ["order.phone"] = ("Telefon", "Phone"),
        ["order.courier"] = ("Kurye", "Courier"),
        ["order.courier_none"] = ("Henüz atanmadı", "Not assigned yet"),
        ["order.eta"] = ("Tahmini teslim yaklaşık {0}", "Estimated delivery around {0}"),
        ["order.live"] = ("Haritada canlı takip et", "Track live on map"),
        ["order.eta_min"] = ("Tahmini varış ~{0} dk", "Estimated arrival ~{0} min"),
        ["order.eta_soon"] = ("{0} dk içinde kapıda", "At your door in {0} min"),
        ["order.eta_note"] = ("Saat yaklaşıktır; trafik ve hazırlık süresine göre değişebilir.", "The time is an estimate; it can change with traffic and preparation."),
        ["order.delivered_at"] = ("Teslim edildi: {0}", "Delivered: {0}"),
        ["order.cancelled"] = ("Sipariş iptal edildi. Sebep: {0}", "The order was cancelled. Reason: {0}"),
        ["order.items"] = ("Ürünler", "Items"),
        ["order.refresh_note"] = ("Durum 10 saniyede bir yenilenir.", "The status refreshes every 10 seconds."),
        ["order.not_found"] = ("Bu numarayla size ait bir sipariş yok. Numarayı kontrol edin.", "There is no order of yours with this number. Check the number."),
        ["order.placed"] = ("Siparişiniz alındı. Restoran onayladığında hazırlanmaya başlar.", "Your order was received. The restaurant starts preparing it once it accepts."),
        ["orders.title"] = ("Siparişlerim", "My orders"),
        ["orders.empty"] = ("Henüz siparişiniz yok.", "You have no orders yet."),
        ["orders.no"] = ("Takip no", "Tracking no"),
        ["orders.date"] = ("Tarih", "Date"),
        ["orders.status"] = ("Durum", "Status"),
        ["step.1"] = ("Sipariş alındı", "Order received"),
        ["step.2"] = ("Restoran hazırlıyor", "Restaurant is preparing"),
        ["step.3"] = ("Kurye atandı", "Courier assigned"),
        ["step.4"] = ("Siparişi aldı", "Picked up"),
        ["step.5"] = ("Yolda", "On the way"),
        ["step.6"] = ("Teslim edildi", "Delivered"),
        ["step.cancelled"] = ("İptal edildi", "Cancelled"),
        ["err.not_found"] = ("Sayfa bulunamadı. Restoran listesine dönün.", "Page not found. Go back to the restaurant list."),
        ["err.unreachable"] = ("Transvia'ya şu an ulaşılamıyor. Sepetiniz korunuyor; birkaç dakika sonra tekrar deneyin.", "Transvia cannot be reached right now. Your basket is kept; try again in a few minutes."),
        ["err.key"] = ("Sitenin Transvia bağlantısı geçersiz. provision-sicak-sepet komutunu yeniden çalıştırın.", "The site's Transvia connection is not valid. Run the provision-sicak-sepet command again."),
        ["food.err.side"] = ("Bu restoran adresinizin yakasına teslimat yapmıyor. Kendi yakanızdaki bir restoranı seçin.", "This restaurant does not deliver to your side of the city. Choose a restaurant on your side."),
        ["food.err.min_basket"] = ("Sepet tutarı restoranın en az sepetinin altında. Ürün ekleyip tekrar deneyin.", "The basket total is below the restaurant minimum. Add items and try again."),
        ["food.err.items"] = ("Sepetteki ürünler geçersiz. Sepeti boşaltıp yeniden ekleyin.", "The basket items are not valid. Empty the basket and add them again."),
        ["food.err.address"] = ("Adres eksik. Adresi değiştir sayfasından tamamlayın.", "The address is incomplete. Complete it on the change address page."),
        ["food.err.not_found"] = ("Restoran bulunamadı. Restoran listesinden yeniden seçin.", "Restaurant not found. Choose again from the restaurant list."),
        ["food.err.other"] = ("Sipariş verilemedi. Sepeti kontrol edip tekrar deneyin.", "The order could not be placed. Check the basket and try again.")
    };

    /// <summary>Her zaman "tr": dil değiştirme kaldırıldı; eskiden kaydedilmiş "ss-dil=en" çerezi yok sayılır. EN metinler korunur.</summary>
    public static string Lang(HttpContext http) => "tr";

    public static string Get(string lang, string key) =>
        All.TryGetValue(key, out var v) ? (lang == "en" ? v.En : v.Tr) : key;
}

/// <summary>Görünümlerde kısa erişim: T["anahtar"], T.F("anahtar", a, b).</summary>
public sealed class T(HttpContext http)
{
    public string Lang { get; } = Texts.Lang(http);
    public System.Globalization.CultureInfo Culture => System.Globalization.CultureInfo.GetCultureInfo(Lang == "en" ? "en-GB" : "tr-TR");
    public string this[string key] => Texts.Get(Lang, key);
    public string F(string key, params object?[] args) => string.Format(Culture, this[key], args);
    public string Money(decimal v) => v.ToString("N0", Culture) + " TL";
    /// <summary>Mutfak kodu (kebap, doner...) okunur ada çevrilir; bilinmeyen kod olduğu gibi kalır.</summary>
    public string Cuisine(string code) => Texts.All.ContainsKey("cuisine." + code) ? this["cuisine." + code] : code;
}
