using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

partial class Board {
    static readonly Lazy<BitmapImage> thumbnail=new Lazy<BitmapImage>(()=>
        new BitmapImage(new Uri(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","7paws","thumbnail.png"))));
    static BitmapImage PetThumbnail {get {return thumbnail.Value;}}
}

partial class ControlCenter {
    TextBlock petStatus;
    Board hostedPetBoard;
    public void ReleasePet() {pet.Dispose();}
    void SyncPet(Board live,bool show) {
        // The portable edition is single-instance. The selected output takes precedence.
        Board target=live??(show && !preview.OnlyKeys?preview:null);
        Rect area=target!=null && Array.IndexOf(s.Widgets,WidgetLayout.Pet)>=0?SevenPaws.ScreenSlot(target):Rect.Empty;
        pet.Sync(area);
        if(hostedPetBoard!=null && hostedPetBoard!=target) {
            hostedPetBoard.OriginalPet=false;
            hostedPetBoard.RefreshWidgets();
        }
        hostedPetBoard=target;
        if(target!=null && target.OriginalPet!=pet.Ready) {
            target.OriginalPet=pet.Ready;
            target.RefreshWidgets();
        }
        if(petStatus!=null && petStatus.Text!=pet.Message) petStatus.Text=pet.Message;
    }
    void OriginalPetOptions() {
        petStatus=null;
        if(!s.Widgets.Contains(WidgetLayout.Pet)) return;
        var row=Line("7paws");
        petStatus=Label(pet.Message,14,muted);
        row.Children.Add(petStatus);
        row.Children.Add(ActionButton("重新启动",()=>{pet.Dispose();Wake();}));
    }
}
