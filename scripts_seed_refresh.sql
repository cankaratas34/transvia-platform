/* =====================================================================
   Örnek veriyi "şimdi"ye göre hızlı yenileme (SQL karşılığı).
   Uygulama Development'ta açılışta ve Admin "Örnek veriyi yenile" düğmesiyle
   DemoDataService üzerinden aynı işi (geçmiş teslimler ve kurye konumları dahil) yapar.
   Bu betik yalnızca uygulama çalışmazken elle kullanmak içindir:
   sqlcmd -S "(localdb)\MSSQLLocalDB" -d KuryeOpsDb -I -f 65001 -i scripts_seed_refresh.sql
   ===================================================================== */
Set NoCount On;
Declare @now Datetime2(0) = SysDateTime(), @today Date = Cast(SysDateTime() As Date);

/* Çevrimdışı olmayan kuryeler bugün tüm vardiyalarda */
Insert Into CourierShifts (CourierId, ShiftId, ShiftDate)
Select c.CourierId, s.ShiftId, @today
From Couriers c Cross Join Shifts s
Where c.IsActive = 1 And c.Status <> 'Offline'
  And Not Exists (Select 1 From CourierShifts x Where x.CourierId = c.CourierId And x.ShiftId = s.ShiftId And x.ShiftDate = @today);

/* Örnek siparişler: normal, riskli, gecikmiş, yeni */
Update o Set CreatedAt = DateAdd(Minute, -v.CreatedAgo, @now), PromisedAt = DateAdd(Minute, v.PromisedIn, @now)
From Orders o Join (Values
	('KO-20418', 8, 22), ('KO-20415', 18, 12), ('KO-20417', 95, -5), ('KO-20416', 1, 89),
	('KO-20411', 300, -210), ('KO-20413', 180, -150)
) v(OrderNo, CreatedAgo, PromisedIn) On v.OrderNo = o.OrderNo;

/* Teslimat zamanları siparişle tutarlı olsun */
Update d Set
	AssignedAt  = Case When d.AssignedAt  Is Null Then Null Else DateAdd(Minute, 2, o.CreatedAt) End,
	PickedUpAt  = Case When d.PickedUpAt  Is Null Then Null Else DateAdd(Minute, 4, o.CreatedAt) End,
	DeliveredAt = Case When d.DeliveredAt Is Null Then Null Else DateAdd(Minute, 50, o.CreatedAt) End
From Deliveries d Join Orders o On o.OrderId = d.OrderId
Where o.OrderNo In ('KO-20418','KO-20415','KO-20417','KO-20416','KO-20411','KO-20413');

Print N'Örnek veri zamanları yenilendi.';
