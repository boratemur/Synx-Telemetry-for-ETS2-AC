; Synx Telemetry - electron-builder NSIS ozellestirmesi.
; electron-builder'in kendi sablonu bu makrolari BOS tanimlar; burada override
; ederek kurulum SIRASINDA (dosyalar $INSTDIR'a kopyalandiktan SONRA, ayni
; Yonetici oturumu icinde - nsis.perMachine:true zaten UAC istiyor) iki ek adim
; calistiriyoruz:
;   1) 8181 portu icin URL ACL rezervasyonu (aksi halde Backend README'deki manuel
;      "netsh http add urlacl" adimini kullanici elle calistirmak zorunda kalir).
;   2) ETS2 varsayilan Steam konumunda bulunursa, RenCloud/scs-sdk-plugin
;      (scs-telemetry.dll, projeye vendor/ altinda elle eklendi - bkz.
;      Synx.Telemetry.Desktop/README ETS2 notu) otomatik olarak plugins
;      klasorune kopyalanir. Farkli bir Steam kutuphane konumunda ise bu adim
;      sessizce atlanir - Yardim menusundeki kurulum rehberi manuel talimati
;      icerir.
!include "LogicLib.nsh"

!macro customInstall
  DetailPrint "Synx Telemetry: 8181 portu icin URL ACL izni ekleniyor..."
  nsExec::ExecToLog 'netsh http add urlacl url=http://+:8181/ user=Everyone'
  Pop $0

  DetailPrint "Synx Telemetry: ETS2 telemetri eklentisi araniyor..."
  ${If} ${FileExists} "$PROGRAMFILES32\Steam\steamapps\common\Euro Truck Simulator 2\bin\win_x64\*.*"
    CreateDirectory "$PROGRAMFILES32\Steam\steamapps\common\Euro Truck Simulator 2\bin\win_x64\plugins"
    CopyFiles /SILENT "$INSTDIR\resources\vendor\scs-telemetry.dll" "$PROGRAMFILES32\Steam\steamapps\common\Euro Truck Simulator 2\bin\win_x64\plugins\scs-telemetry.dll"
    DetailPrint "Synx Telemetry: ETS2 eklentisi kuruldu (Program Files (x86))."
  ${ElseIf} ${FileExists} "$PROGRAMFILES64\Steam\steamapps\common\Euro Truck Simulator 2\bin\win_x64\*.*"
    CreateDirectory "$PROGRAMFILES64\Steam\steamapps\common\Euro Truck Simulator 2\bin\win_x64\plugins"
    CopyFiles /SILENT "$INSTDIR\resources\vendor\scs-telemetry.dll" "$PROGRAMFILES64\Steam\steamapps\common\Euro Truck Simulator 2\bin\win_x64\plugins\scs-telemetry.dll"
    DetailPrint "Synx Telemetry: ETS2 eklentisi kuruldu (Program Files)."
  ${Else}
    DetailPrint "Synx Telemetry: ETS2 varsayilan Steam konumunda bulunamadi - eklenti otomatik kurulamadi (bkz. uygulama icindeki Yardim > Kurulum Rehberi)."
  ${EndIf}
!macroend
