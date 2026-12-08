#!/bin/bash
# scen.sh 标签 [场景...]：各场景跑种子 SEEDS（缺省 1 2），J 局并行（缺省 4），输出 local/Clan/sim/runs/标签_场景_种子.txt；B=构建名 选 sync.sh 编的那份；CAL=1、HASH=1 等环境变量原样传给每一局
# 场景：rear 族群在 OE_RUIN15、一只落在隔壁 OE_RUIN09 遇粉蜥；split 族群所在房来了两只吐矛蜥、一只在隔壁安全房；grab 一只在隔壁紧挨粉蜥、多半被叼，看族群救不救；B 粉蜥从下方来犯、地上有矛；C 两只吐矛蜥对整族；clan0 无怪，到点就自己挑避难所去睡（两条候选路线的房都实体化，经深房 OE_RUIN16 去 OE_EXSHELTER 的也在内）；hc 饿着的整族猎几种猎物；carry 幼崽在虫草带里要背出去
cd "$(dirname "$0")"; t=$1; shift
declare -A S
S[B]="SPEAR=22,38 -- clan OE_RUIN09 700 PinkLizard,22,48 Gourmand:36,17 White:34,18:空 White:22,38:空"
S[C]="-- clan OE_RUIN15 900 SpitLizard,62,20;SpitLizard,66,20 Gourmand:73,11 White:60,19 White:54,21:空"
S[clan0]="CAMP=1 FOOD=1 ROOMS=OE_RUIN10,OE_RUIN14,OE_MIDSHELTER,OE_RUIN17,OE_RUIN16,OE_CAVE16,OE_CAVE18,OE_EXSHELTER -- clan OE_RUIN13 4000 - Gourmand:16,19 White:18,19 White:20,19 Slugpup:17,19"
S[carry]="LIFE=OE_RUIN09 -- clan OE_RUIN15 1500 - Gourmand:73,11 White:54,21 Slugpup:60,19"
S[rear]="ROOMS=OE_RUIN09 -- clan OE_RUIN15 900 PinkLizard,22,48@OE_RUIN09 Gourmand:73,11 White:60,19 White:34,18@OE_RUIN09"
S[split]="ROOMS=OE_RUIN09 -- clan OE_RUIN15 900 SpitLizard,62,20;SpitLizard,66,20 Gourmand:73,11 White:60,19 White:34,18@OE_RUIN09"
S[grab]="ROOMS=OE_RUIN09 -- clan OE_RUIN15 1500 PinkLizard,36,17@OE_RUIN09 Gourmand:73,11 White:60,19 White:34,18@OE_RUIN09"
S[hc]="NOFOOD=1 FOOD=1 LIFE=OE_RUIN11 -- clan OE_RUIN11 2500 Yeek,128,4;Yeek,132,4;EggBug,125,4;LanternMouse,135,4 Gourmand:143,4 White:141,3 White:139,3 Slugpup:139,5"
# 几局并行时分着用核，留两个给系统
export NAVTHREADS=${NAVTHREADS:-$(( ($(nproc) - 2) / ${J:-4} > 1 ? ($(nproc) - 2) / ${J:-4} : 1 ))}
for k in ${@:-B C clan0 hc carry}; do for s in ${SEEDS:-1 2}; do
  spec=${S[$k]}; pre=${spec%%--*}; post=${spec#*-- }
  while [ $(jobs -rp | wc -l) -ge ${J:-4} ]; do wait -n; done
  ./run.sh ${t}_${k}_$s RNGSEED=$s $pre -- $post &
done; done
wait
