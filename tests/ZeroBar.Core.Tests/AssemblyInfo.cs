// L (idioma) es global y WidgetOptionsTests lo cambia un momento: en paralelo otros tests leían textos en el idioma equivocado.
// La suite entera tarda ~200 ms, así que corre en serie.
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]
