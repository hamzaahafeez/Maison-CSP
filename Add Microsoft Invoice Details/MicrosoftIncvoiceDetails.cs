using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Add_Microsoft_Invoice_Details
{
    public class MicrosoftIncvoiceDetails : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            ITracingService tracingService = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            IOrganizationServiceFactory serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);
            Entity MicrosoftInvoice = (Entity)context.InputParameters["Target"];

            if (context.MessageName.ToLower() == "create")
            {
                DateTime fromDate = MicrosoftInvoice.GetAttributeValue<DateTime>("csp_fromdate");
                DateTime toDate = MicrosoftInvoice.GetAttributeValue<DateTime>("csp_todate");/////////////////////////////
                //throw new InvalidPluginExecutionException(fromDate.ToString());
                if (fromDate >= toDate)
                {
                    throw new InvalidPluginExecutionException("Invalid FromDate and ToDate!");
                }
                int orderType = MicrosoftInvoice.GetAttributeValue<OptionSetValue>("csp_cspordertype").Value;
                EntityReference mpnId = MicrosoftInvoice.GetAttributeValue<EntityReference>("csp_mpnid");
                var orderLinesDictionary = GetGroupedOrderLines(service, orderType, mpnId);
                //throw new InvalidPluginExecutionException(orderLinesDictionary.Count().ToString());
              
                    foreach (var orderGroup in orderLinesDictionary)
                    {
                        Guid groupKey = orderGroup.Key;
                        List<Entity> orderLines = orderGroup.Value;

                        var groupedOrderLines = orderLines
                         .Where(ol => (ol.Contains("productid") || ol.Contains("productdescription")) && ol.Contains("priceperunit"))
                         .GroupBy(ol =>
                         {
                             var productId = ol.Contains("productid") ? ol.GetAttributeValue<EntityReference>("productid")?.Id.ToString() : null;
                             var productDescription = ol.Contains("productdescription") ? ol.GetAttributeValue<string>("productdescription") : null;
                             var pricePerUnit = ol.GetAttributeValue<Money>("priceperunit")?.Value ?? 0;

                             return new
                             {
                                 ProductIdentifier = productId ?? productDescription, // Use product ID if available, otherwise use description
                                 PricePerUnit = pricePerUnit
                             };
                         })
                         .ToList();

                        foreach (var group in groupedOrderLines)
                        {
                            var productId = group.Key.ProductIdentifier;
                            var pricePerUnit = group.Key.PricePerUnit;
                            var orderedLines = group.OrderBy(ol => ol.GetAttributeValue<DateTime>("createdon")).ToList();

                            int totalQuantity = 0;
                            Entity singleMicrosoftLine = null;

                            foreach (var orderLine in orderedLines)
                            {
                               // tracingService.Trace("Order Line ID: " + orderLine.Id);
                                Entity microsoftLines = new Entity("csp_microsoftinvoicedetail");
                                DateTime startDate = DateTime.MinValue;
                                DateTime endDate = DateTime.MinValue;
                                var subscriptionDate = orderLine.GetAttributeValue<DateTime?>("csp_subscriptiondate") ?? DateTime.MinValue;

                                // throw new InvalidPluginExecutionException(subscriptionDate.Date.ToString());
                                DateTime? aliasOrderDate = null;
                                DateTime? aliasExpiryDate = null;
                                if (orderLine.Contains("order.csp_microsoftorderate"))
                                {
                                    aliasOrderDate = (orderLine["order.csp_microsoftorderate"] as AliasedValue)?.Value as DateTime?;
                                }
                                else
                                {
                                    throw new InvalidPluginExecutionException("Erorr : Null Order Start Date in " + orderLine.GetAttributeValue<EntityReference>("salesorderid").Name);

                                }
                                if (orderLine.Contains("order.csp_expirydate"))
                                {
                                    aliasExpiryDate = (orderLine["order.csp_expirydate"] as AliasedValue)?.Value as DateTime?;
                                }
                                else
                                {
                                    throw new InvalidPluginExecutionException("Erorr : Null Order Expiry Date in " + orderLine.GetAttributeValue<EntityReference>("salesorderid").Name);
                                }

                                var aliasFrequency = (AliasedValue)orderLine.Attributes["order.csp_microsoftbillingfrequency"];

                                int billingFrequencyValue = 862600000;
                                if (aliasFrequency != null && aliasFrequency.Value is OptionSetValue)
                                {
                                    OptionSetValue billingFrequencyOption = (OptionSetValue)aliasFrequency.Value;
                                    billingFrequencyValue = billingFrequencyOption.Value;
                                }
                                if (aliasOrderDate != null)
                                {
                                    DateTime? orderDate = aliasOrderDate.Value as DateTime?;
                                    //Monthly
                                    if (billingFrequencyValue == 862600000)
                                    {
                                        if (orderDate.HasValue)
                                        {
                                            DateTime tempDate = orderDate.Value;
                                            int day = tempDate.Day;
                                            int daysInMonth = DateTime.DaysInMonth(fromDate.Year, fromDate.Month);

                                            // Ensure the day is within the valid range for the target month
                                            if (day > daysInMonth)
                                            {
                                                // throw new InvalidPluginExecutionException("day > daysInMonth");
                                                day = daysInMonth; // Adjust day to the maximum valid day
                                            }

                                            startDate = new DateTime(fromDate.Year, fromDate.Month, day);
                                            endDate = startDate.AddMonths(1);

                                            //////////////////////////////////////////////////////////////////////////////
                                            if (subscriptionDate.Date < startDate.Date)
                                            {
                                                startDate = subscriptionDate;
                                            }

                                                if (aliasExpiryDate.Value < endDate)
                                                {
                                                    endDate = aliasExpiryDate.Value;
                                                }
                                           
                                        }
                                    }

                                    // Annully
                                    else if (billingFrequencyValue == 862600001)
                                    {
                                        if (orderDate.HasValue)
                                        {
                                            DateTime tempDate = orderDate.Value;
                                            int day = tempDate.Day;
                                            int month = tempDate.Month;
                                            startDate = new DateTime(fromDate.Year, month, day);
                                            endDate = startDate.AddYears(1).AddDays(-1);


                                            if (!(startDate.Date >= fromDate.Date && startDate.Date <= toDate.Date))
                                            {
                                                if (!(subscriptionDate.Date >= fromDate.Date && subscriptionDate.Date <= toDate.Date) || subscriptionDate == DateTime.MinValue)
                                                {
                                                    continue;
                                                }

                                            }
                                            if (subscriptionDate.Date < startDate.Date)
                                            {
                                                startDate = subscriptionDate;
                                            }

                                                if (aliasExpiryDate.Value < endDate)
                                                {
                                                    endDate = aliasExpiryDate.Value;
                                                }
                                           

                                        }
                                    }

                                }
                                int quantity = (int)orderLine.GetAttributeValue<decimal>("quantity");
                                if (subscriptionDate.Date >= startDate.Date)
                                {
                                    service.Create(CreateMicrosoftInvoiceDetail(service, MicrosoftInvoice, orderLine, subscriptionDate.Date, endDate, quantity));
                                }
                                else
                                {
                                    if (singleMicrosoftLine == null)
                                    {
                                        singleMicrosoftLine = CreateMicrosoftInvoiceDetail(service, MicrosoftInvoice, orderLine, startDate, endDate, quantity);
                                    }

                                    totalQuantity += quantity;
                                }
                            }

                            if (singleMicrosoftLine != null)
                            {
                                singleMicrosoftLine["csp_quantity"] = totalQuantity;
                                service.Create(singleMicrosoftLine);
                            }
                        }
                    }
                    // throw new InvalidPluginExecutionException("Ex Error");

               

                //MicrosoftInvoice["csp_invoicecreated"] = true;
                //service.Update(MicrosoftInvoice);
            }
            if (context.MessageName.ToLower() == "update")
            {
                QueryExpression query = new QueryExpression("csp_microsoftinvoicedetail");
                query.ColumnSet.AddColumns("csp_customer", "csp_totalamount", "csp_customeramount", "csp_rebateamount");
                query.Criteria.AddCondition("csp_microsoftinvoice", ConditionOperator.Equal, MicrosoftInvoice.Id);
                EntityCollection microsoftcoll = service.RetrieveMultiple(query);

                var csp_microsoftinvoicedetail = microsoftcoll.Entities
                    .GroupBy(e => e.GetAttributeValue<EntityReference>("csp_customer").Id)
                    .Select(group => new
                    {
                        CustomerId = group.Key,
                        CustomerName = group.FirstOrDefault()?.GetAttributeValue<EntityReference>("csp_customer")?.Name ?? string.Empty,
                        TotalAmount = group.Sum(e => e.GetAttributeValue<Money>("csp_totalamount")?.Value ?? 0),
                        TotalCustomerAmount = group.Sum(e => e.GetAttributeValue<Money>("csp_customeramount")?.Value ?? 0),
                        RebateAmount = group.Sum(e => e.GetAttributeValue<Money>("csp_rebateamount")?.Value ?? 0),
                    })
                    .ToList();

                QueryExpression microsoftquery = new QueryExpression("csp_microsoftinvoicedata")
                {
                    ColumnSet = new ColumnSet(true)
                };
                microsoftquery.Criteria.AddCondition("csp_microsoftinvoice", ConditionOperator.Equal, MicrosoftInvoice.Id);
                EntityCollection microsoftdatacoll = service.RetrieveMultiple(microsoftquery);

                if (microsoftdatacoll.Entities.Count == 0) throw new InvalidPluginExecutionException("Please Import Microsoft Invoice Data");
                var groupedmicrosoftdata = microsoftdatacoll.Entities
     .GroupBy(e => e.GetAttributeValue<string>("new_domainname"))
     .Select(group => new
     {
         CustomerDomain = group.Key,
         TotalAmountforCustomer = group.Sum(e =>
             e.GetAttributeValue<Money>("csp_total")?.Value ?? 0m) // Retrieve Money type and get Value
     })
     .ToList();


                /////////////////////////////////////////////////////////////////////////////
                foreach (var group in groupedmicrosoftdata)
                {
                    string domainname = group.CustomerDomain;
                    QueryExpression qr = new QueryExpression("account");
                    qr.ColumnSet.AddColumns("name", "websiteurl");
                    qr.Criteria.AddCondition("websiteurl", ConditionOperator.Equal, domainname);

                    EntityCollection accountColl = service.RetrieveMultiple(qr);
                    if (accountColl.Entities.Count == 0)
                    {
                        Entity newRecord = new Entity("csp_unmatchedrecord");
                        newRecord["csp_name"] = domainname;
                        newRecord["csp_microsoftinvoice"] = new EntityReference("csp_microsoftinvoice", MicrosoftInvoice.Id);
                        newRecord["csp_microsoftinvoiceamount"] = new Money(group.TotalAmountforCustomer);
                        service.Create(newRecord);
                    }
                    else
                    {
                        Entity account = accountColl.Entities.First();
                        var matchingRecord = csp_microsoftinvoicedetail
                                    .FirstOrDefault(data => data.CustomerId.Equals(account.Id));
                        //decimal totalAmountForCustomer = 0;


                        if (matchingRecord != null)
                        {
                            Entity newRecord = new Entity("csp_cspmicrosoftinvoice");
                            newRecord["csp_name"] = account.GetAttributeValue<string>("name");
                            newRecord["csp_customer"] = new EntityReference("account", account.Id);
                            newRecord["csp_microsoftinvoice"] = new EntityReference("csp_microsoftinvoice", MicrosoftInvoice.Id);
                            newRecord["csp_cspinvoiceamount"] = new Money(matchingRecord.TotalAmount);
                            newRecord["csp_totalcustomeramount"] = new Money(matchingRecord.TotalCustomerAmount);
                            newRecord["csp_rebateamount"] = new Money(matchingRecord.RebateAmount);
                            newRecord["csp_microsoftinvoiceamount"] = new Money(group.TotalAmountforCustomer);
                            newRecord["csp_difference"] = new Money(matchingRecord.TotalAmount - group.TotalAmountforCustomer);

                            QueryExpression invoicedata = new QueryExpression("csp_microsoftinvoicedata");
                            invoicedata.Criteria.AddCondition("new_domainname", ConditionOperator.Equal, account.GetAttributeValue<string>("websiteurl"));
                            invoicedata.Criteria.AddCondition("csp_microsoftinvoice", ConditionOperator.Equal, MicrosoftInvoice.Id);

                            EntityCollection entcoll = service.RetrieveMultiple(invoicedata);
                            //throw new InvalidPluginExecutionException("This: " + entcoll.Entities.Count());

                            invoicedata.Criteria.AddCondition("new_subscriptiondescription", ConditionOperator.Equal, "Azure plan");
                            invoicedata.ColumnSet.AddColumn("csp_total");
                            EntityCollection entcollazureamount = service.RetrieveMultiple(invoicedata);
                            if (entcollazureamount.Entities.Count > 0)
                            {
                                decimal azureamount = 0;
                                foreach (Entity ent in entcollazureamount.Entities)
                                {
                                    azureamount += ent.GetAttributeValue<Money>("csp_total").Value;
                                }
                                newRecord["csp_azureplantotalamount"] = new Money(azureamount);
                            }
                            Guid temp = service.Create(newRecord);

                            if (entcoll.Entities.Count > 0)
                            {
                                foreach (Entity ent in entcoll.Entities)
                                {
                                    ent["csp_cspinvoice"] = new EntityReference("csp_cspmicrosoftinvoice", temp);
                                    service.Update(ent);
                                }
                            }
                            QueryExpression cspinvoice = new QueryExpression("csp_microsoftinvoicedetail");
                            cspinvoice.Criteria.AddCondition("csp_customer", ConditionOperator.Equal, account.Id);
                            cspinvoice.Criteria.AddCondition("csp_microsoftinvoice", ConditionOperator.Equal, MicrosoftInvoice.Id);
                            EntityCollection cspinvoices = service.RetrieveMultiple(cspinvoice);
                            if (cspinvoices.Entities.Count > 0)
                            {
                                foreach (Entity ent in cspinvoices.Entities)
                                {
                                    ent["csp_cspinvoice"] = new EntityReference("csp_cspmicrosoftinvoice", temp);
                                    service.Update(ent);
                                }
                            }

                        }
                        else
                        {
                            //throw new InvalidPluginExecutionException("Account Name: "+ account.GetAttributeValue<string>("name"));
                            Entity newRecord = new Entity("csp_unmatchedrecord");
                            newRecord["csp_name"] = domainname;
                            newRecord["csp_customer"] = new EntityReference("account", account.Id);
                            newRecord["csp_microsoftinvoice"] = new EntityReference("csp_microsoftinvoice", MicrosoftInvoice.Id);
                            newRecord["csp_microsoftinvoiceamount"] = new Money(group.TotalAmountforCustomer);
                            service.Create(newRecord);

                        }
                    }

                }









            }
        }
        private Entity CreateMicrosoftInvoiceDetail(IOrganizationService service, Entity microsoftInvoice, Entity OrderLines, DateTime startDate, DateTime endDate, int quantity)
        {
            Entity MicrosoftLines = new Entity("csp_microsoftinvoicedetail");

            MicrosoftLines["csp_name"] = OrderLines.GetAttributeValue<EntityReference>("salesorderid").Name;
            MicrosoftLines["csp_order"] = OrderLines.GetAttributeValue<EntityReference>("salesorderid");
            MicrosoftLines["csp_orderline"] = new EntityReference("salesorderdetail", OrderLines.GetAttributeValue<Guid>("salesorderdetailid"));
            MicrosoftLines["csp_microsoftinvoice"] = new EntityReference("csp_microsoftinvoice", microsoftInvoice.Id);

            Money price = OrderLines.GetAttributeValue<Money>("priceperunit");
            MicrosoftLines["csp_cspunitprice"] = price;
            MicrosoftLines["csp_rebate"] = OrderLines.GetAttributeValue<decimal>("csp_rebatepercentage");
            var customer = (AliasedValue)OrderLines.Attributes["order.customerid"];
            MicrosoftLines["csp_customer"] = customer.Value;

            var freq = OrderLines.GetAttributeValue<AliasedValue>("order.csp_microsoftbillingfrequency");
            MicrosoftLines["csp_microsoftbillingfrequency"] = freq.Value;

            MicrosoftLines["csp_product"] = OrderLines.GetAttributeValue<EntityReference>("productid");
            MicrosoftLines["csp_quantity"] = quantity;
            MicrosoftLines["csp_customeramount"] = OrderLines.GetAttributeValue<Money>("csp_totalselliingprice");
            MicrosoftLines["csp_fromdate"] = startDate.Date;
            MicrosoftLines["csp_todate"] = endDate.Date;
            return MicrosoftLines;

        }
        public Dictionary<Guid, List<Entity>> GetGroupedOrderLines(IOrganizationService service, int OrderType, EntityReference MPNID)
        {
            var fetchXml = $@"<fetch version='1.0' output-format='xml-platform' mapping='logical' distinct='false'>
                        <entity name='salesorderdetail'>
                            <attribute name='productid' />
                            <attribute name='priceperunit' />
                            <attribute name='quantity' />
                            <attribute name='salesorderdetailid' />
                            <attribute name='productdescription' />
                            <attribute name='baseamount' />
                            <attribute name='csp_totalselliingprice' />
                            <attribute name='createdon' />
                            <attribute name='salesorderid' />
                            <attribute name='csp_subscriptiondate' />
                            <attribute name='csp_rebatepercentage' />
                            <order attribute='csp_subscriptiondate' descending='false' />
                            <filter type='and'>
                                <condition attribute='csp_rebatepercentage' operator='not-null' />
                                <condition attribute='quantity' operator='not-null' />
                                <condition attribute='priceperunit' operator='not-null' />
                                <condition attribute='salesorderid' operator='not-null' />
                            </filter>
                            <link-entity name='salesorder' from='salesorderid' to='salesorderid' link-type='inner' alias='order'>
                                <attribute name='csp_microsoftorderate' />
                                <attribute name='csp_expirydate' />
                                <attribute name='csp_mpnidd' />
                                <attribute name='customerid' />
                                <attribute name='csp_customeramount' />
                                <attribute name='csp_cspordertype' />
                                <attribute name='csp_microsoftbillingfrequency' />
                                <filter type='and'>
                                    <condition attribute='csp_microsoftorderate' operator='not-null' />
                                    <condition attribute='csp_cspordertype' operator='eq' value='{OrderType}' />
                                    <condition attribute='statecode' operator='eq' value='0' />
                                    <condition attribute='csp_mpnidd' operator='eq' value='{MPNID.Id}' />
                                </filter>
                            </link-entity>
                        </entity>
                      </fetch>";
            //     <condition attribute='customerid' operator='eq' value='cbde1693-09be-ef11-b8e9-000d3a314c19' />
            EntityCollection orderLines = service.RetrieveMultiple(new FetchExpression(fetchXml));
            // throw new InvalidPluginExecutionException(orderLines.Entities.Count().ToString());

            // Group order lines by salesorderid
            var groupedOrderLines = orderLines.Entities
                                              .Where(line => line.Contains("salesorderid"))
                                              .GroupBy(line => line.GetAttributeValue<EntityReference>("salesorderid").Id)
                                              .ToDictionary(group => group.Key, group => group.ToList());

            return groupedOrderLines;
        }
    }
}
