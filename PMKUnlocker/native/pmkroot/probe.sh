#!/system/bin/sh
D=/data/local/tmp/pmkroot
$D/pmkrootd >/dev/null 2>&1 </dev/null &
sleep 1
echo "cap_bytes=$( $D/pmksu -c 'yes a | head -c 2000000' | wc -c )"
echo "nested=$( $D/pmksu -c 'sh -c "id -u"' )"
echo "quote=$( $D/pmksu -c "echo 'a b'" )"
echo "pipe=$( $D/pmksu -c 'id -u | tr 0 R' )"
echo "exit=$( $D/pmksu -c 'exit 9'; echo rc=$? )"
echo "big_tail=$( $D/pmksu -c 'yes a | head -c 2000000' | tail -c 40 )"
pkill -x pmkrootd
echo "alive=$( pidof pmkrootd )"