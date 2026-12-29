using TPRandomizer.Assets.CLR0;
using System.Collections.Generic;

namespace TPRandomizer
{
    internal static class IsoTextureMapping
    {
        internal static void Add(IsoPatchPlan plan, FileCreationSettings settings)
        {
            // Convert fcSetting to isoRgba colors
            IsoRgba heartColor = CLR0.ReadRgb(settings.heartColor);
            IsoRgba hTunicBodyColor = CLR0.ReadRgb(settings.hTunicBodyColor);
            IsoRgba msBladeColor = CLR0.ReadRgb(settings.msBladeColor);
            IsoRgba msHandleColor = CLR0.ReadRgb(settings.msHandleColor);
            IsoRgba woodSwordColor = CLR0.ReadRgb(settings.woodSwordColor);
            IsoRgba ordonSwordColor = CLR0.ReadRgb(settings.ordonSwordColor);
            IsoRgba mTunicArmorColor = CLR0.ReadRgb(settings.mTunicArmorColor);
            IsoRgba spinnerColor = CLR0.ReadRgb(settings.spinnerColor);
            IsoRgba wolfColor = CLR0.ReadRgb(settings.wolfColor);

            // Cosmetic option lists. These are dynamic lists that contain variable numbers of entries
            List<IsoCosmeticOption> itemIcons = new();
            List<IsoCosmeticOption> magicArmorColors = new();
            List<IsoCosmeticOption> equipmentColors = new();
            List<IsoCosmeticOption> msPedestalColors = new();

            // Heart Color
            if (heartColor != null)
            {
                // Piece of Heart
                plan.AddTexture(
                    "res/Object/Always.arc",
                    "bmde/o_g_hutk.bmd",
                    0xFF010103,
                    IsoRecolorType.Material,
                    heartColor
                );

                // Heart Container
                plan.AddTexture(
                    "res/Object/Always.arc",
                    "bmde/o_g_hutu.bmd",
                    0xFF010103,
                    IsoRecolorType.Material,
                    heartColor
                );

                // Heart Refill
                plan.AddTexture(
                    "res/Object/Always.arc",
                    "bmde/o_g_hart.bmd",
                    0xFF010100,
                    IsoRecolorType.Material,
                    heartColor
                );

                // Heart - Cutscene
                plan.AddTexture(
                    "res/Object/Demo31_10.arc",
                    "bmde/demo31_oghart_cut10_gp_1.bmd",
                    0xFF010100,
                    IsoRecolorType.Material,
                    heartColor
                );

                // Get Demo - Heart Piece
                plan.AddTexture(
                    "res/Object/O_gD_hutk.arc",
                    "bmde/o_gd_hutk.bmd",
                    0xFF010103,
                    IsoRecolorType.Material,
                    heartColor
                );

                // Get Demo - Heart Container
                plan.AddTexture(
                    "res/Object/O_gD_hutu.arc",
                    "bmde/o_gd_hutu.bmd",
                    0xFF010103,
                    IsoRecolorType.Material,
                    heartColor
                );
            }

            // Hero's Tunic - Body
            if (hTunicBodyColor != null)
            {
                // Hero's Tunic
                plan.AddTexture(
                    "res/Object/Kmdl.arc",
                    "bmwr/al.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    hTunicBodyColor
                );
            }

            
            

            // Auru's Memo

            // Icon
            itemIcons.Add(IsoCosmeticOption.Greyscale("timg/im_kakioki_48.bti", 0, new IsoRgba(77, 53, 41, 255)));

            // Model
            plan.AddTexture(
                    "res/Object/O_gD_mem2.arc",
                    "bmdr/o_gd_memo.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    new IsoRgba(77, 53, 41, 255)
                );



            // Wood Sword
            if (woodSwordColor != null)
            {
                // Item icon
                itemIcons.Add(
                    IsoCosmeticOption.Greyscale(
                        "timg/im_kinobou_48.bti",
                        0,
                        woodSwordColor
                    )
                );
            }

            // Ordon Sword
            if (ordonSwordColor != null)
            {
                // Item Icon
                itemIcons.Add(
                    IsoCosmeticOption.Greyscale(
                        "timg/tt_kokirinoken_s3_tc.bti",
                        0,
                        ordonSwordColor
                    )
                );

                // Equipment
                equipmentColors.Add(
                   IsoCosmeticOption.Greyscale(
                       "bmwr/al_swa.bmd",
                       0,
                       ordonSwordColor
                   )
               );
            }

            
            

            // Mmdl - Magic Armor
            
            if (mTunicArmorColor != null)
            {
                magicArmorColors.Add(
                    IsoCosmeticOption.Hue(
                        "bmwr/ml.bmd",
                        0,
                        new IsoRgba(180, 30, 30, 255),
                        mTunicArmorColor,
                        25
                    )
                );
            }


            

            // Spinner
            if (spinnerColor != null)
            {
                equipmentColors.Add(
                    IsoCosmeticOption.Hue(
                        "bmdr/al_sp.bmd",
                        0,
                        new IsoRgba(66, 36, 16, 255),
                        spinnerColor,
                        25
                    )
                );
            }

            
            if (msHandleColor != null)
            {
                // Equipment
                equipmentColors.Add(
                    IsoCosmeticOption.Greyscale(
                        "bmwe/al_swm.bmd",
                        0,
                        msHandleColor
                    )
                );

                // MS Pedestal in Grove
                msPedestalColors.Add(
                    IsoCosmeticOption.Greyscale(
                        "bmdr/o_al_swm.bmd",
                        1,
                        msHandleColor
                    )
                );
            }

            if (msBladeColor != null)
            {
                // Equipment
                equipmentColors.Add(
                    IsoCosmeticOption.Greyscale(
                        "bmwe/al_swm.bmd",
                        2,
                        msBladeColor
                    )
                );

                // MS Pedestal Blade
                msPedestalColors.Add(
                    IsoCosmeticOption.Greyscale(
                        "bmdr/o_al_swm.bmd",
                        3,
                        msBladeColor
                    )
                );

                // Item Icon
                itemIcons.Add(
                    IsoCosmeticOption.Greyscale(
                        "timg/ni_mastersword_48.bti",
                        0,
                        CLR0.SoftenColor(msBladeColor)
                    )
                );
            }

            


            // Wmdl - Wolf Link and Midna on Back
            if (wolfColor != null)
            {
                // Wolf Link
                plan.AddTexture(
                    "res/Object/Wmdl.arc",
                    "bmwr/wl.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    wolfColor
                );
            }


           

            // Custom Sketch Actor
            plan.AddTexture(
                    "res/Object/O_gD_mem3.arc",
                    "bmdr/o_gd_memo.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    new IsoRgba(76, 119, 180, 255)
                );

            // Custom Unpowered Rod Actor
            plan.AddTexture(
                    "res/Object/O_gD_CROD1.arc",
                    "bmdr/o_gd_al_crod.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    new IsoRgba(33, 20, 20, 255)
                );

            // Enemy color palette changes
            if (settings.randomizeEnemyCosmetics)
            {
                IsoRgba enemyColor1; // Random color to be applied when a model has multiple texture/material to be colored. - Reusable
                IsoRgba enemyColor2; // Random color to be applied when a model has multiple texture/material to be colored. - Reusable

                // Armos
                plan.AddTexture(
                    "res/Object/E_ai.arc",
                    "bmdr/ai.bmd",
                    0xFFFF0201,
                    IsoRecolorType.Material,
                    CLR0.GenerateRandomColor()
                 );

                // Baba Serpent
                plan.AddTexture(
                    "res/Object/E_db.arc",
                    "bmdr/db.bmd",
                    1,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(41, 11, 7, 255),
                    25
                );

                // Baby Gohma
                plan.AddTexture(
                    "res/Object/E_gm.arc",
                    "bmdv/gb.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                 );

                // Bari
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                        "res/Object/E_dk.arc",
                        IsoCosmeticOption.Greyscale("bmdr/dk.bmd", 0, enemyColor1),
                        IsoCosmeticOption.Greyscale("bmdr/dk.bmd", 1, enemyColor1)
                    );

                // Beamos - GM
                plan.AddTexture(
                    "res/Object/Obj_bm.arc",
                    "bmdr/bm.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                 );

                // Beamos - ToT
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                        "res/Object/Obj_lv6bm.arc",
                        IsoCosmeticOption.Greyscale("bmde/bm6.bmd", 0, enemyColor1),
                        IsoCosmeticOption.Greyscale("bmde/bm6.bmd", 1, enemyColor1)
                    );

                // Big Baba
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                        "res/Object/E_gb.arc",
                        IsoCosmeticOption.Greyscale("bmdr/gb.bmd", 0, enemyColor1),
                        IsoCosmeticOption.Hue("bmdr/gf.bmd", 1, new IsoRgba(61, 40, 42, 255), enemyColor1, 25)
                    );

                // Bokoblin - Blue
                plan.AddTexture(
                    "res/Object/E_oc.arc",
                    "bmdr/oc.bmd",
                    0,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(29, 28, 35, 255),
                    25
                 );

                // Bokoblin - Red
                plan.AddTexture(
                    "res/Object/E_oc2.arc",
                    "bmdr/oc2.bmd",
                    0,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(29, 20, 25, 255),
                    25
                 );

                // Bombling
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                        "res/Object/E_bi.arc",
                        IsoCosmeticOption.Hue("bmdr/bi.bmd", 0, new IsoRgba(20, 23, 8, 255), enemyColor1, 25),
                        IsoCosmeticOption.Hue("bmdr/bi.bmd", 3, new IsoRgba(20, 23, 8, 255), enemyColor1, 25)
                    );

                // Bombfish
                plan.AddTexture(
                    "res/Object/E_bg.arc",
                    "bmdr/bg.bmd",
                    0,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(7, 19, 20, 255),
                    25
                 );
                
                // Bomskit
                plan.AddTexture(
                    "res/Object/E_cr.arc",
                    "bmdr/cr.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                 );
                
                // Bubble
                plan.AddTexture(
                    "res/Object/E_bu.arc",
                    "bmdr/bu.bmd",
                    1,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                 );

                // Bulblin
                plan.AddTexture(
                    "res/Object/E_rd.arc",
                    "bmdr/rd.bmd",
                    0,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(19, 22, 9, 255),
                    20
                 );
                
                // Chilfos
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/E_kk.arc",
                    IsoCosmeticOption.Greyscale("bmde/kk.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmde/kk_weapon.bmd", 0, enemyColor1)
                );

                // Chu Worm
                plan.AddTexture(
                        "res/Object/E_sm.arc",
                        "bmdr/sc.bmd",
                        1,
                        IsoRecolorType.Greyscale,
                        CLR0.GenerateRandomColor()
                     );

                // Darknut - ToT
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/B_tnp.arc",
                    IsoCosmeticOption.Hue("bmdr/tn.bmd", 0, new IsoRgba(22, 15, 16, 255), enemyColor1, 20),
                    IsoCosmeticOption.Greyscale("bmdr/tn_armor_arm_l.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmdr/tn_armor_arm_r.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmdr/tn_armor_chest_b.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmdr/tn_armor_chest_f.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmdr/tn_armor_head_b.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmdr/tn_armor_head_f.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmdr/tn_armor_shoulder_l.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmdr/tn_armor_shoulder_r.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmdr/tn_armor_waist_b.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmdr/tn_armor_waist_f.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmdr/tn_armor_waist_l.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmdr/tn_armor_waist_r.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Hue("bmdr/tn_shield.bmd", 0, new IsoRgba(35, 31, 25, 255), enemyColor1, 20),
                    IsoCosmeticOption.Hue("bmdr/tn_sword_a.bmd", 0, new IsoRgba(49, 41, 28, 255), enemyColor1, 20)
                );

                // Darknut - Enemy
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/B_tnp2.arc",
                    IsoCosmeticOption.Hue("bmdr/tn2.bmd", 0, new IsoRgba(22, 15, 16, 255), enemyColor1, 20),
                    IsoCosmeticOption.Greyscale(@"bmdr/tn2_armor_arm_l.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale(@"bmdr/tn2_armor_arm_r.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale(@"bmdr/tn2_armor_chest_b.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale(@"bmdr/tn2_armor_chest_f.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale(@"bmdr/tn2_armor_head_b.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale(@"bmdr/tn2_armor_head_a.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale(@"bmdr/tn2_armor_shoulder_l.bmd",0, enemyColor1),
                    IsoCosmeticOption.Greyscale(@"bmdr/tn2_armor_shoulder_r.bmd",0, enemyColor1),
                    IsoCosmeticOption.Greyscale(@"bmdr/tn2_armor_waist_b.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale(@"bmdr/tn2_armor_waist_f.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale(@"bmdr/tn2_armor_waist_l.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale(@"bmdr/tn2_armor_waist_r.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale(@"bmdr/tn2_shield.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Hue("bmdr/tn2_sword_a.bmd", 0, new IsoRgba(49, 41, 28, 255), enemyColor1, 20),
                    IsoCosmeticOption.Hue("bmdr/tn2_mace.bmd", 0, new IsoRgba(45, 41, 32, 255), enemyColor1, 20)
                );

                // Deku Baba
                plan.AddTexture(
                    "res/Object/E_hb.arc",
                    "bmdr/hb.bmd",
                    1,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(42, 49, 48, 255),
                    80
                 );

                // Deku Like
                plan.AddTexture(
                    "res/Object/E_DF.arc",
                    "bmdr/df.bmd",
                    0,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(32, 15, 16, 255),
                    25
                 );

                // Dodongo
                plan.AddTexture(
                    "res/Object/E_dd.arc",
                    "bmdr/dd.bmd",
                    1,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(64, 14, 3, 255),
                    25
                 );

                // Dinalfos
                plan.AddTexture(
                    "res/Object/E_mf.arc",
                    "bmdr/mf.bmd",
                    0,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(16, 7, 0, 255),
                    25
                 );

                // Keese
                plan.AddTexture(
                    "res/Object/E_ba.arc",
                    "bmdr/ba.bmd",
                    0,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(37, 19, 3, 255),
                    25
                 );

                // Keese - Fire
                plan.AddTexture(
                    "res/Object/E_fb.arc",
                    "bmdr/fb.bmd",
                    0,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(38, 7, 0, 255),
                    25
                 );

                // Water Toadpoli
                plan.AddTexture(
                    "res/Object/E_tk.arc",
                    "bmdr/tk.bmd",
                    0,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(12, 24, 27, 255),
                    25
                 );

                // Fire Toadpoli
                plan.AddTexture(
                    "res/Object/E_tk2.arc",
                    "bmdr/tk2.bmd",
                    2,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(27, 9, 3, 255),
                    25
                 );
                
                // Freezard
                plan.AddTexture(
                    "res/Object/E_fl.arc",
                    "bmde/fl_model.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                 );

                // Guay
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/E_ge.arc",
                    IsoCosmeticOption.Greyscale("bmdr/ge_model.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmdr/ge_model.bmd", 1, enemyColor1)
                );

                // Helmasaur/Helmasaurus
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/E_mm.arc",
                    IsoCosmeticOption.Greyscale("bmdr/dm.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmdr/mm.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmdr/mm.bmd", 1, enemyColor1)
                );

                // Helmasaur/Helmasaurus Armor
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/E_mm_mt.arc",
                    IsoCosmeticOption.Greyscale("bmdr/dm_met.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmdr/mt.bmd", 0, enemyColor1)
                );

                // Kargarok - Enemy
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.AddTexture(
                    "res/Object/E_kr.arc",
                    "bmdr/kr.bmd",
                    0,
                    IsoRecolorType.Hue,
                    enemyColor1,
                    new IsoRgba(39, 29, 22, 255),
                    25
                 );

                // Kargarok - Plumm
                plan.AddTexture(
                    "res/Object/E_kc.arc",
                    "bmdr/kc.bmd",
                    0,
                    IsoRecolorType.Hue,
                    enemyColor1, // note: uses same color as enemy karg
                    new IsoRgba(39, 29, 22, 255),
                    25
                 );

                // Leever
                plan.AddTexture(
                    "res/Object/E_rb.arc",
                    "bmdr/rb.bmd",
                    0,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(22, 47, 25, 255),
                    80
                 );

                // Lizalfos
                plan.AddTexture(
                    "res/Object/E_dn.arc",
                    "bmdr/dn.bmd",
                    1,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Mini Freezard
                plan.AddTexture(
                    "res/Object/E_fz.arc",
                    "bmde/fz.bmd",
                    0xFF010100,
                    IsoRecolorType.Material,
                    CLR0.GenerateRandomColor()
                );

                // Moldorm
                plan.AddTexture(
                    "res/Object/E_sw.arc",
                    "bmdr/sw.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Poe - Normal
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/E_hp.arc",
                    // Outer Lantern Glow
                    IsoCosmeticOption.Material("bmdr/ef_glow.bmd", 0xFFFF0200, enemyColor1),
                    // Inner Lantern Glow
                    IsoCosmeticOption.Material("bmdr/ef_glow.bmd", 0xFFFF0100, enemyColor1)
                );

                // Poe - AG
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/E_po.arc",
                    // Outer Lantern Glow
                    IsoCosmeticOption.Material("bmdr/ef_glow.bmd", 0xFFFF0200, enemyColor1),
                    // Inner Lantern Glow
                    IsoCosmeticOption.Material("bmdr/ef_glow.bmd", 0xFFFF0100, enemyColor1)
                );

                // Puppet
                plan.AddTexture(
                    "res/Object/E_fs.arc",
                    "bmdr/fs.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Rat
                plan.AddTexture(
                    "res/Object/E_ms.arc",
                    "bmdr/ms.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Redead Knight
                plan.AddTexture(
                    "res/Object/E_gi.arc",
                    "bmdr/gi.bmd",
                    1,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(50, 46, 45, 255),
                    80
                );

                // Shadow Beast
                plan.AddTexture(
                    "res/Object/E_s2.arc",
                    "bmdr/s2.bmd",
                    1,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Shadow Bulblin
                plan.AddTexture(
                    "res/Object/E_rdy.arc",
                    "bmdr/yb.bmd",
                    1,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Shadow Deku Baba
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/E_yd.arc",
                    IsoCosmeticOption.Greyscale("bmdr/yd.bmd", 2, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmdr/yd.bmd", 0, enemyColor1)
                );

                // Shadow Insect - Winged
                plan.AddTexture(
                    "res/Object/E_tm.arc",
                    "bmdr/tm_tw.bmd",
                    0xFF01FF03,
                    IsoRecolorType.Material,
                    CLR0.GenerateRandomColor()
                );

                // Shadow Insect - Ground
                plan.AddTexture(
                    "res/Object/E_ym.arc",
                    "bmdr/ym_tw.bmd",
                    0xFF01FF02,
                    IsoRecolorType.Material,
                    CLR0.GenerateRandomColor()
                );

                // Shadow Kargorok - Carrier
                plan.AddTexture(
                    "res/Object/E_yc.arc",
                    "bmdr/yc.bmd",
                    1,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Shadow Kargorok - Enemy
                plan.AddTexture(
                    "res/Object/E_yr.arc",
                    "bmdr/yr.bmd",
                    1,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Shadow Keese
                plan.AddTexture(
                    "res/Object/E_yk.arc",
                    "bmdr/yk.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Shadow Vermin
                plan.AddTexture(
                    "res/Object/E_yg.arc",
                    "bmdr/yg.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Shell Blade
                plan.AddTexture(
                    "res/Object/E_sb.arc",
                    "bmdr/sb.bmd",
                    0,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(31, 18, 16, 255),
                    25
                );

                // Skullfish
                plan.AddTexture(
                    "res/Object/E_sg.arc",
                    "bmdr/sg.bmd",
                    0,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(41, 20, 12, 255),
                    25
                );

                // Skulltula
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/E_st.arc",
                    IsoCosmeticOption.Hue("bmdr/st2.bmd", 1, new IsoRgba(31, 4, 3, 255), enemyColor1, 25),
                    IsoCosmeticOption.Hue("bmdr/st.bmd", 1, new IsoRgba(31, 4, 3, 255), enemyColor1, 25)
                );

                // Stalfos
                plan.AddTexture(
                    "res/Object/E_sf.arc",
                    "bmdr/sf.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Stalhound
                plan.AddTexture(
                    "res/Object/E_sh.arc",
                    "bmdr/sh.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Stalkin
                plan.AddTexture(
                    "res/Object/E_bs.arc",
                    "bmdr/bs.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Staltroop
                plan.AddTexture(
                    "res/Object/E_zs.arc",
                    "bmde/zs.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Tektite - Blue
                plan.AddTexture(
                    "res/Object/E_ttb.arc",
                    "bmdr/tt_b.bmd",
                    0,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(19, 28, 35, 255),
                    25
                );

                // Tektite - Red
                plan.AddTexture(
                    "res/Object/E_ttr.arc",
                    "bmdr/tt.bmd",
                    0,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(42, 14, 6, 255),
                    25
                );

                // Toado
                plan.AddTexture(
                    "res/Object/E_ot.arc",
                    "bmdr/ot.bmd",
                    0,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(19, 25, 31, 255),
                    25
                );

                // Torch Slug
                plan.AddTexture(
                    "res/Object/E_hm.arc",
                    "bmdr/hm.bmd",
                    0xFF00FF00,
                    IsoRecolorType.Material,
                    CLR0.GenerateRandomColor()
                );

                // Walltula
                plan.AddTexture(
                    "res/Object/E_ws.arc",
                    "bmdr/ws.bmd",
                    0,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(42, 9, 22, 255),
                    25
                );

                // White Wolfos
                plan.AddTexture(
                    "res/Object/E_ww.arc",
                    "bmdr/ww.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Young Gohma
                plan.AddTexture(
                    "res/Object/E_kg.arc",
                    "bmdr/kg.bmd",
                    3,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(19, 27, 32, 255),
                    25
                );

                // Zant Head
                plan.AddTexture(
                    "res/Object/E_zm.arc",
                    "bmdr/zm.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Zant Hand
                plan.AddTexture(
                    "res/Object/E_zh.arc",
                    "bmdv/zh.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Ook
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/E_mk.arc",
                    IsoCosmeticOption.Greyscale("bmdr/bm.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmdr/bm.bmd", 1, enemyColor1),
                    IsoCosmeticOption.Hue("bmdr/mk.bmd", 0, new IsoRgba(89, 37, 24, 255), enemyColor1, 20)
                );

                // Ook - Diababa
                plan.Cosmetics.AddGroup(
                    "res/Object/E_mb.arc",
                    IsoCosmeticOption.Hue("bmdr/mb.bmd", 0, new IsoRgba(89, 37, 24, 255), enemyColor1, 20),
                    IsoCosmeticOption.Hue("bmdr/mg.bmd", 1, new IsoRgba(20, 23, 8, 255), enemyColor1, 25)
                );

                // Dangoro
                plan.AddTexture(
                    "res/Object/E_gob.arc",
                    "bmdr/mg.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Deku Toad
                plan.AddTexture(
                    "res/Object/E_dt.arc",
                    "bmdv/dt.bmd",
                    5,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Death Sword
                plan.AddTexture(
                    "res/Object/E_va.arc",
                    "bmde/va_weapon.bmd",
                    1,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Darkhammer
                plan.AddTexture(
                    "res/Object/E_th.arc",
                    "bmdv/th.bmd",
                    0xFFFF0100,
                    IsoRecolorType.Material,
                    CLR0.GenerateRandomColor()
                );

                // Darkhammer - Ball and Chain
                plan.AddTexture(
                    "res/Object/E_th_ball.arc",
                    "bmde/ib.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Skull Kid
                plan.AddTexture(
                    "res/Object/E_pm.arc",
                    "bmdr/pm.bmd",
                    4,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(43, 26, 13, 255),
                    25
                );
                // Texture index 3 is the leaf on his back; left unchanged for now.

                // King Bulblin
                plan.AddTexture(
                    "res/Object/E_rdb.arc",
                    "bmdr/rb.bmd",
                    0,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(25, 28, 16, 255),
                    25
                );

                // Aeralfos
                plan.AddTexture(
                    "res/Object/B_gg.arc",
                    "bmdr/gg.bmd",
                    0,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Phantom Zant
                enemyColor1 = CLR0.GenerateRandomColor();
                enemyColor2 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/E_pz.arc",
                    IsoCosmeticOption.Material("bmdv/pz.bmd", 0xFFFF0000, enemyColor1),
                    // The Lines on Zant's outfit.
                    IsoCosmeticOption.Material("bmdv/pz.bmd", 0xFFFF0200, enemyColor2),
                    IsoCosmeticOption.Material("bmdv/pz.bmd", 0xFFFF0002, enemyColor1)
                );

                // Diababa
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/B_bq.arc",
                    IsoCosmeticOption.Hue("bmdv/bq.bmd", 8, new IsoRgba(49, 18, 13, 255), enemyColor1, 25),
                    IsoCosmeticOption.Greyscale("bmdv/bq.bmd", 0, enemyColor1)
                );

                // Diababa - Baba Head
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/B_bh.arc",
                    IsoCosmeticOption.Hue("bmdv/bh.bmd", 3, new IsoRgba(56, 17, 18, 255), enemyColor1, 25),
                    IsoCosmeticOption.Greyscale("bmdv/bh.bmd", 0, enemyColor1)
                );

                // Fyrus
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/E_fm.arc",
                    IsoCosmeticOption.Material("bmdr/fm.bmd", 0xFF00FF01, enemyColor1),
                    IsoCosmeticOption.Material("bmdr/fm.bmd", 0xFF00FF02, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmde/fm_core.bmd", 2, enemyColor1)
                );

                // Morpheel
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/B_oh.arc",
                    IsoCosmeticOption.Hue("bmdv/oi_head.bmd", 0, new IsoRgba(48, 4, 3, 255), enemyColor1, 25),
                    IsoCosmeticOption.Hue("bmdv/oi_head.bmd", 3, new IsoRgba(48, 4, 3, 255), enemyColor1, 25),
                    IsoCosmeticOption.Hue("bmdv/oh_core.bmd", 3, new IsoRgba(48, 4, 3, 255), enemyColor1, 25),
                    IsoCosmeticOption.Greyscale("bmdv/oh.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Hue("bmdr/oi_body.bmd", 0, new IsoRgba(48, 4, 3, 255), enemyColor1, 25),
                    IsoCosmeticOption.Hue("bmdr/oi_fina.bmd", 0, new IsoRgba(48, 4, 3, 255), enemyColor1, 25),
                    IsoCosmeticOption.Hue("bmdr/oi_finb.bmd", 0, new IsoRgba(48, 4, 3, 255), enemyColor1, 25),
                    IsoCosmeticOption.Hue("bmdr/oi_finc.bmd", 0, new IsoRgba(48, 4, 3, 255), enemyColor1, 25),
                    IsoCosmeticOption.Hue("bmdr/oi_tail.bmd", 0, new IsoRgba(48, 4, 3, 255), enemyColor1, 25)
                );

                // Stallord
                enemyColor1 = CLR0.GenerateRandomColor();
                enemyColor2 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/B_ds.arc",
                    // Zant
                    IsoCosmeticOption.Material("bmde/znta.bmd", 0xFFFF0100, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmde/znta.bmd", 0, enemyColor2),
                    IsoCosmeticOption.Greyscale("bmde/znta.bmd", 2, enemyColor2),
                    IsoCosmeticOption.Greyscale("bmde/zk.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmde/ds.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmde/ds_head.bmd", 0, enemyColor1)
                );

                // Blizetta
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/B_yo.arc",
                    IsoCosmeticOption.Material("bmde/yo01.bmd", 0xFFFF0100, enemyColor1),
                    IsoCosmeticOption.Material("bmde/yo02.bmd", 0xFFFF0100, enemyColor1),
                    IsoCosmeticOption.Material("bmde/yo_core.bmd", 0xFFFF0100, enemyColor1),
                    IsoCosmeticOption.Material("bmde/yo_core.bmd", 0xFFFF0101, enemyColor1),
                    IsoCosmeticOption.Material("bmde/yo_core.bmd", 0xFFFF0102, enemyColor1),
                    IsoCosmeticOption.Material("bmde/yo_core.bmd", 0xFFFF0103, enemyColor1),
                    IsoCosmeticOption.Material("bmde/yo_core.bmd", 0xFFFF0104, enemyColor1),
                    IsoCosmeticOption.Material("bmde/yo_core.bmd", 0xFFFF0105, enemyColor1),
                    IsoCosmeticOption.Material("bmde/yo_core.bmd", 0xFFFF0106, enemyColor1),
                    IsoCosmeticOption.Material("bmde/yo_core.bmd", 0xFFFF0107, enemyColor1),
                    IsoCosmeticOption.Material("bmde/yo_core.bmd", 0xFFFF0108, enemyColor1),
                    IsoCosmeticOption.Material("bmde/yo_ice.bmd", 0xFFFF0100, enemyColor1),
                    IsoCosmeticOption.Material("bmde/yo_ice.bmd", 0xFFFF0200, enemyColor1)
                );

                // Armogohma
                plan.AddTexture(
                    "res/Object/B_gm.arc",
                    "bmdv/goma.bmd",
                    1,
                    IsoRecolorType.Greyscale,
                    CLR0.GenerateRandomColor()
                );

                // Argorok
                enemyColor1 = CLR0.GenerateRandomColor();
                enemyColor2 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/B_dr.arc",
                    IsoCosmeticOption.Greyscale("bmde/dr.bmd", 5, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmde/dr.bmd", 3, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmde/dr.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmde/dr_part_a.bmd", 0, enemyColor2),
                    IsoCosmeticOption.Greyscale("bmde/dr_part_b.bmd", 0, enemyColor2),
                    IsoCosmeticOption.Greyscale("bmde/dr_part_c.bmd", 0, enemyColor2),
                    IsoCosmeticOption.Greyscale("bmde/dr_part_dl.bmd", 0, enemyColor2),
                    IsoCosmeticOption.Greyscale("bmde/dr_part_dr.bmd", 0, enemyColor2)
                );

                // Zant
                enemyColor1 = CLR0.GenerateRandomColor();
                enemyColor2 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/B_zan.arc",
                    IsoCosmeticOption.Material("bmdr/zan.bmd", 0xFFFF0202, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmdr/zan.bmd", 0, enemyColor1),
                    IsoCosmeticOption.Greyscale("bmdr/zan.bmd", 1, enemyColor2),
                    IsoCosmeticOption.Greyscale("bmdr/zz.bmd", 1, enemyColor2)
                );

                // Twilit Bloat
                enemyColor1 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/E_yb.arc",
                    IsoCosmeticOption.Material("bmdr/yb_tw.bmd", 0xFF01FF00, enemyColor1),
                    IsoCosmeticOption.Material("bmdr/yb_tw.bmd", 0xFF01FF01, enemyColor1),
                    IsoCosmeticOption.Material("bmdr/yb_tw.bmd", 0xFF01FF02, enemyColor1),
                    IsoCosmeticOption.Material("bmdr/yb_tw.bmd", 0xFF01FF04, enemyColor1)
                );

                // Puppet Zelda
                plan.AddTexture(
                    "res/Object/Hzelda.arc",
                    "bmdr/hzelda.bmd",
                    0,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(25, 18, 22, 255),
                    25
                );

                // Beast Ganon
                plan.AddTexture(
                    "res/Object/B_mgn.arc",
                    "bmdr/mgn.bmd",
                    0,
                    IsoRecolorType.Hue,
                    CLR0.GenerateRandomColor(),
                    new IsoRgba(42, 23, 19, 255),
                    25
                );

                // Ganondorf - Boss
                enemyColor1 = CLR0.GenerateRandomColor();
                enemyColor2 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/B_gnd.arc",
                    IsoCosmeticOption.Hue("bmdv/egnd.bmd", 0, new IsoRgba(54, 47, 38, 255), enemyColor1, 25),
                    IsoCosmeticOption.Hue("bmdv/egnd.bmd", 6, new IsoRgba(42, 23, 19, 255), enemyColor2, 25)
                );

                // Ganondorf
                enemyColor1 = CLR0.GenerateRandomColor();
                enemyColor2 = CLR0.GenerateRandomColor();
                plan.Cosmetics.AddGroup(
                    "res/Object/gnd.arc",
                    IsoCosmeticOption.Hue("bmdr/gnd.bmd", 3, new IsoRgba(54, 47, 38, 255), enemyColor1, 25),
                    IsoCosmeticOption.Hue("bmdr/gnd.bmd", 11, new IsoRgba(42, 23, 19, 255), enemyColor2, 25)
                );

            }


            // Item Icons
            plan.Cosmetics.AddGroup(
                    "res/Layout/itemicon.arc",
                    itemIcons.ToArray()
                );

            // Mmdl - Magic Armor
            if (magicArmorColors.Count > 0)
            {
                plan.Cosmetics.AddGroup(
                    "res/Object/Mmdl.arc",
                    magicArmorColors.ToArray()
                );
            }

            // Alink - Equipment
            if (equipmentColors.Count > 0)
            {
                plan.Cosmetics.AddGroup(
                    "res/Object/Alink.arc",
                    equipmentColors.ToArray()
                );
            }

            // MstrSword - MS In Pedestal
            if (msPedestalColors.Count > 0)
            {
                plan.Cosmetics.AddGroup(
                    "res/Object/MstrSword.arc",
                    msPedestalColors.ToArray()
                );
            }
        }
    }
}
