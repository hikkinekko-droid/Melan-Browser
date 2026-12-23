using System;
using System.IO;
using System.Windows.Forms;
using System.Drawing;

sealed partial class Orbit
{
    static void Check(bool ok,string reason){if(!ok)throw new Exception(reason);}
    void Slide(bool open)
    {
        RequestDrawer(open);
        for(int i=0;i<20 && drawerTimer.Enabled;i++)StepDrawer();
        Check(drawerWidth==(open?Drawer:Rail),"Drawer did not finish");
    }
    void CheckPlacement(Placement position)
    {
        SetPlacement(position);
        Check(!strip.Bounds.IntersectsWith(host.Bounds) && !host.Bounds.IntersectsWith(toolbar.Bounds),"Overlap");
        Check(placement==position && File.ReadAllText(LayoutFile)==position.ToString().ToLowerInvariant(),"Placement not saved");
        Check(strip.Width*strip.Height+host.Width*host.Height+toolbar.Width*toolbar.Height==ClientSize.Width*ClientSize.Height,"Gap");
        Check(strip.ClientRectangle.Contains(add.Bounds),"New tab out of bounds");
        Check(field.Left>=209 && field.Right<=ClientSize.Width-106,"Toolbar overlap");
        Check(field.Right<=proxyBadge.Left-8 && proxyBadge.Right<=ClientSize.Width-72,"Proxy or address field overlap");
        foreach(Control item in toolbar.Controls)Check(item.Text!="Магазин","Unexpected store button");
        Check(!strip.ClientRectangle.Contains(new Point(-1,15)) && TabAt(new Point(-1,15))==-1,"Negative hit");
        var selected=current;
        int i=pages.IndexOf(selected);
        int offset=(i-first)*Slot+15;
        Check(TabAt(side?new Point(22,offset):new Point(offset,20))==i,"Tab hit area");
        if(side){
            var bounds=host.Bounds;
            Check(CloseArea(i).IsEmpty,"Hidden close");
            Slide(true);
            Check(bounds==host.Bounds && strip.Width==Drawer && (rightRail?strip.Right==ClientSize.Width:strip.Left==0),"Expansion");
            Check(strip.ClientRectangle.Contains(add.Bounds) && add.Text.Length>0,"Expanded add");
        }
        var box=CloseArea(i);
        Check(!box.IsEmpty && strip.ClientRectangle.Contains(box),"Missing close button");
        Check(TabAt(box.Location)==i,"Close hit area");
        TabMouseDown(strip,new MouseEventArgs(MouseButtons.Left,1,box.X+8,box.Y+10,0));
        TabMouseUp(strip,new MouseEventArgs(MouseButtons.Left,1,box.X+35,box.Y+10,0));
        Check(current==selected && pages.Count==18,"Drag out closed tab");
        if(side)Slide(false);
    }
    [STAThread]
    static void CheckLayout()
    {
        Application.EnableVisualStyles();
        using(var model=new Orbit()){
            model.ClientSize=new Size(1390,780);model.starting=false;
            foreach(var t in new[]{"Почта","Календарь","Новости","Документы","Музыка","Настройки"})
                model.pages.Add(new Page{Window=model,Title=t,LastUrl=Home});
            model.current=model.pages[1];
            var group=new TabGroup{Name="Работа"};
            model.GroupPage(model.pages[1],group);model.GroupPage(model.pages[3],group);
            foreach(Placement pos in Enum.GetValues(typeof(Placement))){
                model.SetPlacement(pos);
                if(model.side)model.Slide(true);
                int slot=model.Slot;
                Func<int,Point> pt=i=>model.side?new Point(24,slot*i+17):new Point(slot*i+22,19);
                Check(model.RowAt(pt(1))==group && model.TabAt(pt(2))==1,"Group geometry");
                var header=pt(1);
                model.TabMouseDown(model.strip,new MouseEventArgs(MouseButtons.Left,1,header.X,header.Y,0));
                slot=model.Slot;
                Check(group.Folded && model.tabRows.Count==5 && model.TabAt(pt(2))==3,"Group fold");
                model.ToggleGroup(group);slot=model.Slot;
                var p=model.current;model.BeginDrag(p,pt(2));
                var move=pt(3);if(model.side)move.Y-=7;else move.X-=7;
                model.DragAt(new MouseEventArgs(MouseButtons.Left,1,move.X,move.Y,0));
                Check(model.dragging && model.strip.Cursor==Cursors.Arrow && model.pages[2]==p && model.shifts.Count==1,"Animated group reorder");
                if(pos==Placement.Left){
                    using(var bmp=new Bitmap(model.strip.Width,model.strip.Height)){
                        model.strip.DrawToBitmap(bmp,model.strip.ClientRectangle);bmp.Save("tests/drag.png");
                    }
                }
                model.EndDrag(move);model.PruneMotion(model.motionClock.ElapsedMilliseconds+250);
                Check(!model.motionTimer.Enabled && model.strip.Cursor==Cursors.Arrow,"Drag end");
                model.MoveWithin(p,1);
                var extra=model.pages[4];model.BeginDrag(extra,pt(5));
                model.DragAt(new MouseEventArgs(MouseButtons.Left,1,header.X,header.Y,0));
                model.EndDrag(header);
                Check(extra.Group==group && model.pages[3]==extra,"Drop onto group header");
                model.GroupPage(extra,null);model.MoveWithin(extra,4);
                if(pos==Placement.Left){
                    using(var bmp=new Bitmap(model.strip.Width,model.strip.Height)){
                        model.strip.DrawToBitmap(bmp,model.strip.ClientRectangle);bmp.Save("tests/groups-panel.png");
                    }
                }
                if(model.side)model.Slide(false);
            }
            model.ToggleGroup(group);SaveSession();var saved=LoadSession()[0];
            Check(saved.Groups[1].Folded && saved.Groups[1].Id==saved.Groups[2].Id && saved.Groups[1].Name=="Работа","Session group");
            using(var restored=new Orbit(model)){
                restored.pages.Add(new Page{Window=restored});restored.current=restored.pages[0];
                restored.RestoreBackground(saved);
                Check(restored.pages[1].Group==restored.pages[2].Group && restored.tabRows.Count==5,"Restore collapsed header");
                foreach(var p in restored.pages)p.Dispose();
            }
            foreach(var p in model.pages)p.Dispose();
            Console.WriteLine("OK: live groups, headers, animation, arrow, collapse and restore");
        }
        using(var form=new Orbit())
        {
            foreach(Control button in form.toolbar.Controls)
                if(button is ToolButton)Check(((ToolButton)button).Symbol!="close" && ((ToolButton)button).Symbol!="plus","Extra toolbar button");
            for(int i=0;i<18;i++)form.pages.Add(new Page());
            var selected=form.pages[14];
            form.current=selected;
            foreach(int width in new[]{680,1024,1390,1920})
            {
                form.ClientSize=new Size(width,600);
                foreach(Placement position in Enum.GetValues(typeof(Placement)))form.CheckPlacement(position);
            }
            foreach(Placement position in new[]{Placement.Right,Placement.Top,Placement.Bottom,Placement.Left}){
                form.SetPlacement(position);
                if(form.side)form.Slide(true);
                int i=form.first;
                if(form.pages[i]==selected)i++;
                var target=form.pages[i];
                var box=form.CloseArea(i);
                var click=new MouseEventArgs(MouseButtons.Left,1,box.X+10,box.Y+10,0);
                form.TabMouseDown(form.strip,click);
                form.TabMouseUp(form.strip,click);
                Check(!form.pages.Contains(target) && form.current==selected,"Wrong tab closed");
            }
            Check(form.pages.Count==14,"Close count");
            form.MoveWithin(selected,0);
            Check(form.pages[0]==selected,"Reordering");
            form.pages[0].LastUrl="https://example.test/first";
            form.pages[1].PendingUrl="https://example.test/second";
            form.pages[2].LastUrl="file:///C:/test";
            form.starting=false;
            using(var sibling=new Orbit(form)){
                var testPage=new Page{Window=sibling,LastUrl=GroupsPage};
                sibling.pages.Add(testPage);sibling.current=testPage;
                SaveSession();
                var snapshot=LoadSession();
                Check(snapshot.Count==2 && snapshot[0].Active==0 && snapshot[0].Urls.Count==14 &&
                    snapshot[0].Urls[1]==form.pages[1].PendingUrl && snapshot[0].Urls[2]==Home &&
                    snapshot[1].Urls[0]==GroupsPage,"Session roundtrip");
                testPage.Dispose();
            }
            Check(SafePage("javascript:alert(1)")==Home && SafePage("https://a:b@example.test/")==Home,"Unsafe session URL");
            var vault=new LoginVault();
            vault.Rows.Add(new LoginVault.Login{Origin="https://demo.test",User="demo",Secret="test-only",Note=""});
            vault.Save(VaultPath);form.SyncVault(true);
            Check(form.vaultPanel!=null,"Missing native vault");
            form.SyncVault(false);
            vault.Rows.Clear();vault.Save(VaultPath);
            Console.WriteLine("OK: reordering, encrypted two-window session, deferred tabs, URL filtering, native vault creation");
            foreach(var page in form.pages)page.Dispose();
            form.tips.Dispose();form.timer.Dispose();form.drawerTimer.Dispose();form.domainFont.Dispose();
        }
        using(var form=new Orbit()){Check(form.placement==Placement.Left,"Restore failed");}
        Console.WriteLine("OK: 16 layouts, hover, close areas, drag cancellation, background closing, persistence.");
    }
}

