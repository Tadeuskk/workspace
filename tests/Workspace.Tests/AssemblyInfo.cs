using Xunit;

// Loc (idioma) y Store (carpeta de datos) son globales: las pruebas corren de a una para no pisarse.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
