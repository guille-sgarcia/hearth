# pictures.sh SCENE: the pictures of one scene, into $SHOTS. Run in game/, with GODOT set.
s="$SHOTS/$1"
shot() { echo "hud:off;wait:30;shot:$s-$1.png;hud:on"; }
ops="wait:40;marks:1;marks:1;marks:1;walls:up"
W=1280x720; Q=medium
case $1 in
  hud) W=1600x900; ops="$ops;plot;wait:40;marks:1;marks:1;focus:42,-15.5;view:0.35,0.62,15;cat:garden;wait:20;tool:terrain;wait:10;click:39.4,-15.6;wait:20;ground:dip;wait:10;click:44.8,-15.4;wait:40;ground:rise;hover:42,-20.5;wait:60;shot:$s-tools.png;tool:garden-bench;wait:10;hover:40.9,-15.2;wait:60;shot:$s-bench.png;hover:44.8,-15.4;wait:30;shot:$s-bench-dip.png;tool:picket;wait:10;drag:37.5,-14>46.5,-14;wait:30;shot:$s-fence.png;up:46.5,-14;wait:20;tool:garden-bench;click:40.9,-16.6;wait:20;tool:move;wait:10;click:40.9,-16.6;wait:40;shot:$s-chosen.png;$(shot after)";;
  stone) ops="$ops;hill:rise,5.6,12,3.2,1.1;hill:rise,10,12,3.2,1.1;hill:rise,14.4,12,3.2,1.1;wait:20;lay:garden-bench,5.5,13.8,0;lay:garden-bench,8,13.8,0;lay:garden-bench,12.5,13.8,0;wait:60;focus:5.5,13.8;view:0.4,0.45,4.5;$(shot a);focus:8,13.8;$(shot b);focus:12.5,13.8;$(shot c);view:0.2,0.9,12;focus:10,14;$(shot all);undo;undo;undo;wait:60;$(shot gone)";;
  path) ops="$ops;plot;wait:40;marks:1;tool:plant;wait:5;click:42,-18;wait:10;tool:path;wait:5;click:37.5,-17;wait:5;click:46.8,-16.5;wait:20;tool:move;focus:42,-17;view:0.4,0.55,9;$(shot level);hill:rise,42,-16,3.2,1.1;wait:60;$(shot hill);view:0.9,0.25,7;$(shot hill-low);hill:dip,45,-19.5,3.2,-0.7;wait:60;view:0.4,0.9,10;$(shot dip)";;
  things) ops="$ops;hill:rise,14,23,3.2,1.1;wait:20;lay:rug,14.8,22.4,30;lay:garden-bench,12.6,24.6,20;lay:grill,15.9,24.4,-15;wait:60;focus:14,23;view:0.5,0.5,8;$(shot rug);view:-0.9,0.22,7;$(shot low);view:2.4,0.35,7;$(shot bench);tool:terrain;cat:yard;wait:30;shot:$s-shelf.png";;
  step) ops="$ops;plot;wait:40;marks:1;tool:room;wait:5;drag:38.5,-23.5>45.5,-18.5;wait:8;up:45.5,-18.5;wait:20;tool:door;wait:5;click:42,-18.5,1;wait:20;tool:move;focus:42,-17;view:0.5,0.45,9;$(shot level);hill:rise,42,-15.2,3.2,1.1;wait:60;$(shot rise);view:1.2,0.2,7;$(shot rise-low);hill:dip,42,-15.2,3.2,-1.8;wait:60;$(shot dip)";;
  bushes) ops="$ops;focus:15.2,-11;view:0,0.35,6;$(shot level);hill:dip,15.2,-10.6,3.2,-0.7;wait:60;$(shot dip);view:0.6,0.2,5;$(shot dip-low);hill:rise,15.2,-10.6,3.2,1.5;wait:60;$(shot rise)";;
  ten) ops="$ops;focus:10,27;view:0.2,0.9,42;tool:terrain;wait:20;click:0,27;wait:20;click:5,32;wait:20;click:10,27;wait:20;click:15,32;wait:20;click:20,27;wait:60;$(shot five);view:0.2,0.35,30;$(shot five-low);undo;undo;wait:60;$(shot undone)";;
esac
code=0
timeout 1500 xvfb-run -a -s "-screen 0 1920x1080x24" "$GODOT" --path . --audio-driver Dummy --resolution $W -- --shot="$s.png" --weather=clear --sync-builds --picture=medium --hour=11 --pace=0 --hud=off --build="$ops;print;wait:5" > "$s.log" 2>&1 || code=$?
echo "$1: exit $code"; grep -aE "refused|toasts|xception|ERROR|Vulkan" "$s.log" | cut -c1-240 | sort | uniq -c | head -20
