namespace APC.Debugging
{
    /// <summary>
    /// [최종 형태] Lv.15 자리 (M56-14) — `레벨디자인_v2` `배치 좌표` 탭 Lv.15 줄을 그대로 옮김: "id,x,y,너비,깊이" (m, 부지 왼쪽 위 (0, 0) · x 동 · y 남 · 몸체).
    /// 사장실 오브젝트 · 벨트 · 분류 작업대(엑셀 3 × 3, 우리 모델 10 × 10m라 하차장 옆 자동)는 뺌. 상차장 색은 엑셀에 없어 갈 · 초 · 파 · 보 차례 `임시`.
    /// 엑셀을 고치면 이 표를 다시 뽑는다 (스크래치 스크립트, 커밋 안 함).
    /// </summary>
    static class FinalFormLayout
    {
        public const string Lv15 =
            "ShelfBrown,37,2,3,2;ShelfBrown,43,2,3,2;Sofa,37,7,3,1;Table,43,7,2,2;VendingMachine,37,9,1,1;TrashBin,39,9,1,1;ShelfBrown,49,2,3,2;ShelfBrown,55,2,3,2" +
            ";ShelfBrown,49,7,3,2;ShelfBrown,55,7,3,2;ShelfBrown,61,2,3,2;ShelfBrown,67,2,3,2;ShelfBrown,61,7,3,2;ShelfBrown,67,7,3,2;ShelfBrown,73,2,3,2;ShelfBrow" +
            "n,79,2,3,2;ShelfBrown,73,7,3,2;ShelfBrown,79,7,3,2;ShelfBrown,85,2,3,2;ShelfBrown,91,2,3,2;ShelfBrown,85,7,3,2;ShelfBrown,91,7,3,2;ShelfBrown,97,2,3,2" +
            ";ShelfBrown,103,2,3,2;ShelfBrown,97,7,3,2;ShelfBrown,103,7,3,2;LoadBrown,116,3,4,6;Unload,0,15,4,6;ShelfBrown,25,14,3,2;ShelfBrown,31,14,3,2;ShelfBrow" +
            "n,31,19,3,2;Sofa,25,19,3,1;VendingMachine,25,21,1,1;TrashBin,27,21,1,1;ShelfBrown,37,14,3,2;ShelfBrown,43,14,3,2;ShelfBrown,37,19,3,2;ShelfBrown,43,19" +
            ",3,2;ShelfBrown,49,14,3,2;ShelfBrown,55,14,3,2;ShelfBrown,49,19,3,2;ShelfBrown,55,19,3,2;ShelfBrown,61,14,3,2;ShelfBrown,67,14,3,2;ShelfBrown,61,19,3," +
            "2;ShelfBrown,67,19,3,2;ShelfBrown,73,14,3,2;ShelfBrown,79,14,3,2;ShelfBrown,73,19,3,2;ShelfBrown,79,19,3,2;ShelfBrown,85,14,3,2;ShelfBrown,91,14,3,2;S" +
            "helfBrown,85,19,3,2;ShelfBrown,91,19,3,2;ShelfBrown,97,14,3,2;ShelfBrown,103,14,3,2;ShelfBrown,97,19,3,2;ShelfBrown,103,19,3,2;LoadGreen,116,15,4,6;Un" +
            "load,0,27,4,6;ShelfBrown,25,26,3,2;ShelfBrown,31,26,3,2;ShelfBrown,25,31,3,2;ShelfBrown,31,31,3,2;ShelfBrown,37,26,3,2;ShelfBrown,43,26,3,2;ShelfBrown" +
            ",37,31,3,2;ShelfBrown,43,31,3,2;ShelfBrown,49,26,3,2;ShelfBrown,55,26,3,2;ShelfBrown,49,31,3,2;ShelfBrown,55,31,3,2;ShelfBrown,61,26,3,2;ShelfBrown,67" +
            ",26,3,2;ShelfBrown,61,31,3,2;ShelfBrown,67,31,3,2;ShelfBrown,73,26,3,2;ShelfBrown,79,26,3,2;ShelfBrown,73,31,3,2;ShelfBrown,79,31,3,2;ShelfBrown,85,26" +
            ",3,2;ShelfBrown,91,26,3,2;ShelfBrown,85,31,3,2;ShelfBrown,91,31,3,2;ShelfBrown,97,26,3,2;ShelfBrown,103,26,3,2;ShelfBrown,97,31,3,2;Sofa,103,31,3,1;Ve" +
            "ndingMachine,103,33,1,1;TrashBin,105,33,1,1;LoadBlue,116,27,4,6;Unload,0,39,4,6;ShelfBrown,25,38,3,2;ShelfBrown,31,38,3,2;ShelfBrown,31,43,3,2;Sofa,25" +
            ",43,3,1;VendingMachine,25,45,1,1;TrashBin,27,45,1,1;ShelfBrown,37,38,3,2;ShelfBrown,43,38,3,2;ShelfBrown,37,43,3,2;ShelfBrown,43,43,3,2;ShelfBrown,49," +
            "38,3,2;ShelfBrown,55,38,3,2;ShelfBrown,49,43,3,2;ShelfBrown,55,43,3,2;ShelfBrown,61,38,3,2;ShelfBrown,67,38,3,2;ShelfBrown,61,43,3,2;ShelfBrown,67,43," +
            "3,2;ShelfBrown,73,38,3,2;ShelfBrown,79,38,3,2;ShelfBrown,73,43,3,2;ShelfBrown,79,43,3,2;ShelfBrown,85,38,3,2;ShelfBrown,91,38,3,2;ShelfBrown,85,43,3,2" +
            ";ShelfBrown,91,43,3,2;ShelfBrown,97,38,3,2;ShelfBrown,103,38,3,2;ShelfBrown,97,43,3,2;ShelfBrown,103,43,3,2;LoadPurple,116,39,4,6;Unload,0,51,4,6;Shel" +
            "fGreen,25,50,3,2;ShelfGreen,31,50,3,2;ShelfGreen,25,55,3,2;ShelfGreen,31,55,3,2;ShelfGreen,37,50,3,2;ShelfGreen,43,50,3,2;ShelfGreen,37,55,3,2;ShelfGr" +
            "een,43,55,3,2;ShelfGreen,49,50,3,2;ShelfGreen,55,50,3,2;ShelfGreen,49,55,3,2;ShelfGreen,55,55,3,2;ShelfGreen,61,50,3,2;ShelfGreen,67,50,3,2;ShelfGreen" +
            ",61,55,3,2;ShelfGreen,67,55,3,2;ShelfGreen,73,50,3,2;ShelfGreen,79,50,3,2;ShelfGreen,73,55,3,2;ShelfGreen,79,55,3,2;ShelfGreen,85,50,3,2;ShelfGreen,91" +
            ",50,3,2;ShelfGreen,85,55,3,2;ShelfGreen,91,55,3,2;ShelfGreen,97,50,3,2;ShelfGreen,103,50,3,2;ShelfGreen,97,55,3,2;Sofa,103,55,3,1;VendingMachine,103,5" +
            "7,1,1;TrashBin,105,57,1,1;LoadBrown,116,51,4,6;Unload,0,63,4,6;ShelfGreen,25,62,3,2;ShelfGreen,31,62,3,2;ShelfGreen,31,67,3,2;Sofa,25,67,3,1;VendingMa" +
            "chine,25,69,1,1;TrashBin,27,69,1,1;ShelfGreen,37,62,3,2;ShelfGreen,43,62,3,2;ShelfGreen,37,67,3,2;ShelfGreen,43,67,3,2;ShelfGreen,49,62,3,2;ShelfGreen" +
            ",55,62,3,2;ShelfGreen,49,67,3,2;ShelfGreen,55,67,3,2;ShelfGreen,61,62,3,2;ShelfGreen,67,62,3,2;ShelfGreen,61,67,3,2;ShelfGreen,67,67,3,2;ShelfGreen,73" +
            ",62,3,2;ShelfGreen,79,62,3,2;ShelfGreen,73,67,3,2;ShelfGreen,79,67,3,2;ShelfGreen,85,62,3,2;ShelfGreen,91,62,3,2;ShelfGreen,85,67,3,2;ShelfGreen,91,67" +
            ",3,2;ShelfGreen,97,62,3,2;ShelfGreen,103,62,3,2;ShelfGreen,97,67,3,2;ShelfGreen,103,67,3,2;LoadGreen,116,63,4,6;Unload,0,75,4,6;ShelfGreen,25,74,3,2;S" +
            "helfGreen,31,74,3,2;ShelfGreen,25,79,3,2;ShelfGreen,31,79,3,2;ShelfGreen,37,74,3,2;ShelfGreen,43,74,3,2;ShelfGreen,37,79,3,2;ShelfGreen,43,79,3,2;Shel" +
            "fGreen,49,74,3,2;ShelfGreen,55,74,3,2;ShelfGreen,49,79,3,2;ShelfGreen,55,79,3,2;ShelfGreen,61,74,3,2;ShelfGreen,67,74,3,2;ShelfGreen,61,79,3,2;ShelfGr" +
            "een,67,79,3,2;ShelfGreen,73,74,3,2;ShelfGreen,79,74,3,2;ShelfGreen,73,79,3,2;ShelfGreen,79,79,3,2;ShelfGreen,85,74,3,2;ShelfGreen,91,74,3,2;ShelfGreen" +
            ",85,79,3,2;ShelfGreen,91,79,3,2;ShelfGreen,97,74,3,2;ShelfGreen,103,74,3,2;ShelfGreen,97,79,3,2;Sofa,103,79,3,1;VendingMachine,103,81,1,1;TrashBin,105" +
            ",81,1,1;LoadBlue,116,75,4,6;Unload,0,87,4,6;ShelfBlue,25,86,3,2;ShelfBlue,31,86,3,2;ShelfBlue,31,91,3,2;Sofa,25,91,3,1;VendingMachine,25,93,1,1;TrashB" +
            "in,27,93,1,1;ShelfBlue,37,86,3,2;ShelfBlue,43,86,3,2;ShelfBlue,37,91,3,2;ShelfBlue,43,91,3,2;ShelfBlue,49,86,3,2;ShelfBlue,55,86,3,2;ShelfBlue,49,91,3" +
            ",2;ShelfBlue,55,91,3,2;ShelfBlue,61,86,3,2;ShelfBlue,67,86,3,2;ShelfBlue,61,91,3,2;ShelfBlue,67,91,3,2;ShelfBlue,73,86,3,2;ShelfBlue,79,86,3,2;ShelfBl" +
            "ue,73,91,3,2;ShelfBlue,79,91,3,2;ShelfBlue,85,86,3,2;ShelfBlue,91,86,3,2;ShelfBlue,85,91,3,2;ShelfBlue,91,91,3,2;ShelfBlue,97,86,3,2;ShelfBlue,103,86," +
            "3,2;ShelfBlue,97,91,3,2;ShelfBlue,103,91,3,2;LoadPurple,116,87,4,6;Unload,0,99,4,6;ShelfBlue,25,98,3,2;ShelfBlue,31,98,3,2;ShelfBlue,25,103,3,2;ShelfB" +
            "lue,31,103,3,2;ShelfBlue,37,98,3,2;ShelfBlue,43,98,3,2;ShelfBlue,37,103,3,2;ShelfBlue,43,103,3,2;ShelfBlue,49,98,3,2;ShelfBlue,55,98,3,2;ShelfBlue,49," +
            "103,3,2;ShelfBlue,55,103,3,2;ShelfBlue,61,98,3,2;ShelfBlue,67,98,3,2;ShelfBlue,61,103,3,2;ShelfBlue,67,103,3,2;ShelfBlue,73,98,3,2;ShelfBlue,79,98,3,2" +
            ";ShelfBlue,73,103,3,2;ShelfBlue,79,103,3,2;ShelfBlue,85,98,3,2;ShelfBlue,91,98,3,2;ShelfBlue,85,103,3,2;ShelfBlue,91,103,3,2;ShelfBlue,97,98,3,2;Shelf" +
            "Blue,103,98,3,2;ShelfBlue,97,103,3,2;Sofa,103,103,3,1;VendingMachine,103,105,1,1;TrashBin,105,105,1,1;LoadBrown,116,99,4,6;Unload,0,111,4,6;ShelfPurpl" +
            "e,25,110,3,2;ShelfPurple,31,110,3,2;ShelfPurple,31,115,3,2;Sofa,25,115,3,1;VendingMachine,25,117,1,1;TrashBin,27,117,1,1;ShelfPurple,37,110,3,2;ShelfP" +
            "urple,43,110,3,2;ShelfPurple,37,115,3,2;ShelfPurple,43,115,3,2;ShelfPurple,49,110,3,2;ShelfPurple,55,110,3,2;ShelfPurple,49,115,3,2;ShelfPurple,55,115" +
            ",3,2;ShelfPurple,61,110,3,2;ShelfPurple,67,110,3,2;ShelfPurple,61,115,3,2;ShelfPurple,67,115,3,2;ShelfPurple,73,110,3,2;ShelfPurple,79,110,3,2;ShelfPu" +
            "rple,73,115,3,2;ShelfPurple,79,115,3,2;ShelfPurple,85,110,3,2;ShelfPurple,91,110,3,2;ShelfPurple,85,115,3,2;ShelfPurple,91,115,3,2;ShelfPurple,97,110," +
            "3,2;ShelfPurple,103,110,3,2;ShelfPurple,97,115,3,2;ShelfPurple,103,115,3,2;LoadGreen,116,111,4,6";
    }
}
