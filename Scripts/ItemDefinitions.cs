namespace Foundry;

// Append new enum members; never reorder existing values because saves store enum values.
public enum BuildingType { Miner, Belt, Furnace, Assembler, Inserter, Splitter, UndergroundBelt, BurnerGenerator, PowerPole, Lab, SolarPanel, Accumulator, Pump, Pipe, ChemicalPlant, Turret, Radar, TrainStation, RocketSilo, Storage, FluidTank, OilRefinery, FastBelt, FilterInserter, Rail, Wall, AdvancedAssembler, NuclearReactor, Beacon }
public enum ItemType { None, IronOre, CopperOre, Coal, Stone, IronPlate, CopperPlate, SteelPlate, Gear, Circuit, Wire, SciencePack, AdvancedCircuit, RocketPart, Water, Oil, Plastic, Wood, Engine, Battery, ProcessingUnit, Ammo, LowDensityStructure, RocketFuel, Satellite, SpaceScience, UraniumOre, UraniumFuel }
public enum FluidType { None, Water, CrudeOil, PetroleumGas }

// Hand tools are permanent starting equipment, not inventory resources.
public enum HandTool { Axe, Pickaxe }
