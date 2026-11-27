# InventoryActions

Unload matching items into nearby chests and refill your favorite slots before you head out again. InventoryActions works with your existing backpack layout.

| <a href="https://i.ibb.co/rJYRL18/quickstack.gif"><img src="https://i.ibb.co/rJYRL18/quickstack.gif" alt="Quick Stack moving supplies from a backpack into nearby chests" width="400"></a> | <a href="https://i.ibb.co/kgqHWzbk/restock.gif"><img src="https://i.ibb.co/kgqHWzbk/restock.gif" alt="Restock filling favorite slots with supplies from nearby chests" width="400"></a> |
| --- | --- |
| **Quick Stack** · Hold **E** at a chest.<br>Store items in chests that already hold them. | **Restock** · Hold **Left Alt + E** at a chest.<br>Refill favorite stacks from nearby chests. |

| <a href="https://i.ibb.co/xtpGM34P/quickstackchest.png"><img src="https://i.ibb.co/xtpGM34P/quickstackchest.png" alt="Chest interaction prompt showing both shortcuts" width="320"></a> | <a href="https://i.ibb.co/b5qGKm8k/Inventory-Button.gif"><img src="https://i.ibb.co/b5qGKm8k/Inventory-Button.gif" alt="Restock, Exclude, and Trash buttons sliding into view below the backpack" width="320"></a> |
| --- | --- |
| **Chest shortcuts**<br>Look at a chest to see your key bindings. | **Restock, Exclude, and Trash**<br>Drop an item on the button you want to use. |

<a href="https://i.ibb.co/yFQWpxjF/restocklimit.png"><img src="https://i.ibb.co/yFQWpxjF/restocklimit.png" alt="Restock target editor showing per-item quantities and the Include empty option" width="760"></a>

*Choose how many to keep in each favorite slot. Turn on **Include empty** to refill a slot even after you use its last item.*

## Getting started

Install InventoryActions with a Valheim mod manager, or place `InventoryActions.dll` in `BepInEx/plugins` with **BepInExPack Valheim 5.4.2360** installed.

- **Left Alt + left-click** a backpack slot to mark or unmark it as a favorite. Click **S** on your backpack or an open chest to sort it. Favorite slots stay in place.
- Drop an item on **Restock** to set a target or **Exclude** to block auto pickup. **Trash** asks for confirmation by default.
- **On a controller**, highlight a slot with an empty cursor and tap the **right stick** to open its action menu.
- Press **F6** to cycle the in-game guide. On a controller, use **LT + right stick** with the inventory open.

By default, a favorite stack targets half its maximum. For wood in a regular backpack slot, that’s **25 out of 50**. Quick Stack stores the excess, and Restock tops the stack back up to 25. Restock leaves one piece in each source chest so Quick Stack can find it again.

## Compatibility

InventoryActions can be used client-side on a vanilla server. If installed on the server, all clients need the same version and use the server’s synced settings.

Install only one of **InventoryActions**, **InventorySlots**, or **Quick Stack Store**. InventorySlots already includes these actions.

InventoryActions recognizes equipment slots from **ExtraSlots**, **AzuExtendedPlayerInventory**, and **Equipment and Quick Slots**. With **Path of Valheiman**, the **Tidy Pack** mastery unlocks backpack sorting and nearby Quick Stack by default. [Multiplayer and mod compatibility](https://github.com/sighsorry1029/InventorySlots/blob/main/docs/user/compatibility.md)

[Inventory actions guide](https://github.com/sighsorry1029/InventorySlots/blob/main/docs/user/inventory-actions.md) · [Controller guide](https://github.com/sighsorry1029/InventorySlots/blob/main/docs/user/controller.md) · [Report an issue](https://github.com/sighsorry1029/InventorySlots/issues) · [Discord](https://discord.gg/jkcJCq2sK5)

Quick Stack, Restock, and inventory favorites are based on Goldenrevolver’s [QuickStackStore](https://github.com/Goldenrevolver/QuickStackStore).
