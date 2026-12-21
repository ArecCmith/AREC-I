using System.Collections.Generic;
using UnityEngine;

// ===== Banditlar zavodi =====
// Harbiy baza bilan bir xil ishlaydi: markazda ofis (sardor), atrofida 6 qism.
// Istalgan egallangan qism orqali ofisga kiriladi. Komponent qo'shilganda (yoki Reset bosilganda)
// quyidagi sozlamalar Inspector'ga o'zi yoziladi.
public class BanditBaseSystem : MilitaryBaseSystem
{
    void Reset()
    {
        id = "bandit_factory";
        baseName = "Banditlar zavodi";
        hqName = "Ofis";
        image = "Icons/bandit_zavod";
        lat = 59.0f;          // Kiyevdan ~1000 km shimolda, Sankt-Peterburgdan janubi-g'arbda
        lon = 29.2f;
        radiusKm = 40f;
        labelColor = new Color(1f, 0.62f, 0.45f, 1f);

        hqEncounter = "bandit_office";
        hqLoot = "pistol_ammo:300;medkit:5;alcohol:20";
        hqUnlock = "r_gold_eagle";   // oltin Desert Eagle chizmasi

        // burchaklar shimoldan soat yo'nalishida
        parts = new List<Part>
        {
            new Part { id = "workshop", name = "Sex", encounter = "bandit_workshop", fromDeg = 330f, toDeg = 30f,
                       loot = "tools:20-40;weapon_parts:20-40;screws:30-60;nails:30-60;spring:10-20;wire_coil:10-20;duct_tape:10-20;steel_ingot:10-20" },
            new Part { id = "warehouse", name = "Ombor", encounter = "bandit_warehouse", fromDeg = 30f, toDeg = 90f,
                       loot = "canned_meat:20;stew:15;pickles:15;bread:20;sugar:30;soda:30;alcohol:20;pistol_ammo:100-200;shotgun_ammo:50-100" },
            new Part { id = "garage", name = "Garaj", encounter = "bandit_garage", fromDeg = 90f, toDeg = 150f,
                       loot = "rifle_ammo:100-200;auto_ammo:100-200;gasoline:500;diesel:500;car_parts:10;tools:10" },
            new Part { id = "gate", name = "Avtoturargoh", encounter = "bandit_gate", fromDeg = 150f, toDeg = 210f,
                       loot = "tire:4-8;car_parts:5-10;battery:2-4;gasoline:200-400;diesel:200-400;scrap_metal:30-60" },
            new Part { id = "prison", name = "Qamoqxona", encounter = "bandit_prison", fromDeg = 210f, toDeg = 270f,
                       loot = "medkit:5;bandage:30;antibiotics:10;rope:20;leather:10;simple_armor:2;gas_mask:2" },
            new Part { id = "farm", name = "Ekin maydoni", encounter = "bandit_farm", fromDeg = 270f, toDeg = 330f,
                       loot = "potato:100;corn:50;apple:100;potato_seeds:20;corn_seeds:20;vegetable_seeds:20;fruit_seeds:10" },
        };
    }
}
