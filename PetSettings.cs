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
    double nextPetCheck;
    public void ReleasePet() {pet.Dispose();}
    string PetStatus {get {return output.View==null?"静态预览 · 开启副屏输出后运行":pet.Message;}}
    void SyncPet() {
        // The configuration preview always uses the cached thumbnail.
        Board target=output.View!=null && Array.IndexOf(s.Widgets,WidgetLayout.Pet)>=0?output.View:null;
        // Slot locking is event-driven. Avoid polling the native window at animation FPS.
        if(target==hostedPetBoard && (target==null || (pet.Ready && !keysDirty && Board.Now<nextPetCheck))) return;
        pet.Sync(target==null?Rect.Empty:SevenPaws.ScreenSlot(target));
        nextPetCheck=Board.Now+100;
        if(hostedPetBoard!=null && hostedPetBoard!=target) {
            hostedPetBoard.OriginalPet=false;
            hostedPetBoard.RefreshWidgets();
        }
        hostedPetBoard=target;
        if(target!=null && target.OriginalPet!=pet.Ready) {
            target.OriginalPet=pet.Ready;
            target.RefreshWidgets();
        }
        if(petStatus!=null && petStatus.Text!=PetStatus) petStatus.Text=PetStatus;
    }
    void OriginalPetOptions() {
        petStatus=null;
        if(!s.Widgets.Contains(WidgetLayout.Pet)) return;
        var row=Line("7paws");
        petStatus=Label(PetStatus,14,muted);
        row.Children.Add(petStatus);
        if(output.View!=null) row.Children.Add(ActionButton("重新启动",()=>{pet.Dispose();Wake();}));
    }
}
