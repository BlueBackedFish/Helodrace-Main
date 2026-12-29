# fast rebuild: finish ladder, dims, scaffold, derive, trace, extract, with step times
set -e
cd /c/Users/human/Documents/GitHub/Helodrace-Main; export PYTHONUTF8=1
W=.texture/모듈무기/hipower/wog; K=$W/work; A=ArtSource/LegacyGraph; t(){ echo "  [$SECONDS s] $1"; }
cp $W/map.json $K/wog_map.json; rm -f $K/hipower.svg
python3 -P $A/wog_auto.py dims HiPower --wog $W/raw --map $K/wog_map.json --out $K/dimensions.json | tail -1 | cut -c1-120; t dims
python -I $A/svg_scaffold.py HiPower --svg $K/hipower.svg --dims $K/dimensions.json >/dev/null; t scaffold
python3 -P $A/wog_auto.py derive HiPower --wog $W/raw --map $K/wog_map.json --dims $K/dimensions.json | grep -v "^ *->" | cut -c1-200; t derive
python3 -P $A/wog_trace.py HiPower --wog $W/raw --force --map $K/wog_map.json --work $K | tail -3; t trace
V=ArtSource/HiPowerVector; cp $K/hipower.svg $K/dimensions.json $K/wog_map.json $V/; cp $K/palette.json $V/ 2>/dev/null
sed -i 's/"source": "WOG model browning_hp (no published length given)"/"source": "WOG model browning_hp scaled to the published size of the gun (197 mm long without the hammer spur, 127 mm high)"/' $V/dimensions.json
python -I $V/shade_parts.py; bash $W/extract4.sh; t extract
