using Microsoft.Xrm.Sdk;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Add_Microsoft_Invoice_Details
{
    public class TotalAmountCalulation : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            ITracingService tracingService = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            IOrganizationServiceFactory serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);
            Entity MicrosoftInvoiceDetails = (Entity)context.InputParameters["Target"];

            if (context.MessageName.ToLower() == "create")
            {
                DateTime StartDate = MicrosoftInvoiceDetails.GetAttributeValue<DateTime>("csp_fromdate").AddHours(5);
                DateTime EndDate = MicrosoftInvoiceDetails.GetAttributeValue<DateTime>("csp_todate").AddHours(5);
                int quantity = MicrosoftInvoiceDetails.GetAttributeValue<int>("csp_quantity");
                decimal rebate = MicrosoftInvoiceDetails.GetAttributeValue<decimal>("csp_rebate");
                Money unitprice = MicrosoftInvoiceDetails.GetAttributeValue<Money>("csp_cspunitprice");
                Money Customerprice = MicrosoftInvoiceDetails.GetAttributeValue<Money>("csp_customeramount");
                EntityReference product = MicrosoftInvoiceDetails.GetAttributeValue<EntityReference>("csp_product");
                OptionSetValue frequency = MicrosoftInvoiceDetails.GetAttributeValue<OptionSetValue>("csp_microsoftbillingfrequency");
                int microsoftbillingfrequency = frequency.Value;

                int year = StartDate.Year;
                int month = StartDate.Month;

                int totalDaysInMonth = DateTime.DaysInMonth(year, month);

                //Monthly
                if (microsoftbillingfrequency == 862600000)
                {
                    int daydiffenrence = (EndDate - StartDate).Days;

                    //tracingService.Trace("Product: " + product.Name);
                    //tracingService.Trace("Days in Month: " + totalDaysInMonth);
                    //tracingService.Trace("Diff Days: " + daydiffenrence);
                    if (daydiffenrence == totalDaysInMonth)
                    {

                        decimal totalamount = unitprice.Value * quantity;
                        MicrosoftInvoiceDetails["csp_totalamount"] = new Money(totalamount);
                        MicrosoftInvoiceDetails["csp_rebateamount"] = new Money(totalamount * rebate / 100);
                    }
                    else
                    {
                        if (daydiffenrence > 31)
                            daydiffenrence = 31;
                        decimal totalamount = (unitprice.Value / totalDaysInMonth) * quantity * daydiffenrence;
                        MicrosoftInvoiceDetails["csp_totalamount"] = new Money(totalamount);
                        MicrosoftInvoiceDetails["csp_rebateamount"] = new Money(totalamount * rebate / 100);
                    }
                }
                else if (microsoftbillingfrequency == 862600001)
                {

                    decimal monthlyPrice = unitprice.Value;
                    decimal yearlyPrice = monthlyPrice * 12;
                    decimal dailyPrice = yearlyPrice / 365;

                 //   Console.WriteLine($"Daily Price: {dailyPrice:F4}");

                    // int monthDifference = ((EndDate.Year - StartDate.Year) * 12) + EndDate.Month - StartDate.Month;
                    int daydiffenrence = (EndDate - StartDate).Days;
                    decimal totalamount = dailyPrice * quantity * daydiffenrence;
                    MicrosoftInvoiceDetails["csp_totalamount"] = new Money(totalamount);
                    MicrosoftInvoiceDetails["csp_rebateamount"] = new Money(totalamount * rebate / 100);

                   // decimal temp = Customerprice.Value/totalDaysInMonth;
                    decimal yearlyCustPrice = Customerprice.Value * 12;
                    decimal dailycustprice = yearlyCustPrice/365 * daydiffenrence;
                    MicrosoftInvoiceDetails["csp_customeramount"] = new Money(dailycustprice);

                   // throw new InvalidPluginExecutionException("Diff: " + daydiffenrence);


                    //if (monthDifference == 12)
                    //{
                    //    decimal totalamount = unitprice.Value * quantity * 12;
                    //    MicrosoftInvoiceDetails["csp_totalamount"] = new Money(totalamount);
                    //    MicrosoftInvoiceDetails["csp_rebateamount"] = new Money(totalamount * rebate / 100);
                    //}
                    //else
                    //{
                    //    decimal totalamount = (unitprice.Value * quantity * monthDifference);
                    //    MicrosoftInvoiceDetails["csp_totalamount"] = new Money(totalamount);
                    //    MicrosoftInvoiceDetails["csp_rebateamount"] = new Money(totalamount * rebate / 100);
                    //}

                }


            }
        }
    }
}
